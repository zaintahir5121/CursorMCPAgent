using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Data;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/documents")]
public sealed class DocumentsController(
    IDocumentIngester ingester,
    IOptions<SalesBasicOptions> options,
    ISalesNotifier notifier,
    IServiceScopeFactory scopes) : ControllerBase
{
    [HttpPost("upload")]
    [RequestSizeLimit(40_000_000)]
    public async Task<ActionResult<DocumentIngestResult>> Upload(
        IFormFile file,
        [FromForm] string? vendor = null,
        [FromForm] string? title = null,
        [FromHeader(Name = "X-Admin-Key")] string? adminKey = null,
        CancellationToken ct = default)
    {
        if (!Authorize(adminKey))
        {
            return Unauthorized(new { message = "Set X-Admin-Key header when SalesBasic:AdminApiKey is configured." });
        }

        if (file.Length == 0)
        {
            return BadRequest(new { message = "Empty file." });
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".pdf" or ".docx" or ".txt" or ".md" or ".markdown" or ".csv"))
        {
            return BadRequest(new { message = "Supported types: pdf, docx, txt, md, csv." });
        }

        await using var stream = file.OpenReadStream();
        var result = await ingester.IngestAsync(stream, file.FileName, vendor, title, ct);
        await RememberAsync(result, ct);
        await notifier.NotifyEventAsync(new SalesTeamAlert
        {
            Kind = "knowledge",
            Title = $"Knowledge indexed · {result.FileName}",
            Body = $"{result.ChunkCount} chunks · {result.IndexMode}. {result.Message}"
        }, ct);
        return Ok(result);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DocumentIngestResult>>> List(
        [FromHeader(Name = "X-Admin-Key")] string? adminKey = null,
        CancellationToken ct = default)
    {
        if (!Authorize(adminKey))
        {
            return Unauthorized();
        }

        return Ok(await ingester.ListAsync(ct));
    }

    [HttpGet("status")]
    public ActionResult<object> Status()
    {
        var o = options.Value;
        return Ok(new
        {
            azureOpenAi = o.HasAzureOpenAi,
            azureSearch = o.HasAzureSearch,
            searchIndex = o.AzureSearchIndexName,
            sqlServer = o.SqlServerStatus,
            salesforce = o.HasSalesforce,
            graphCalendar = o.HasGraphCalendar,
            chatDeployment = o.EffectiveChatDeployment,
            embeddingDeployment = o.EmbeddingDeployment,
            adminKeyRequired = !string.IsNullOrWhiteSpace(o.AdminApiKey)
        });
    }

    private bool Authorize(string? adminKey)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return true;
        }

        var expected = options.Value.AdminApiKey;
        return !string.IsNullOrWhiteSpace(expected) &&
               string.Equals(expected, adminKey, StringComparison.Ordinal);
    }

    private async Task RememberAsync(DocumentIngestResult result, CancellationToken ct)
    {
        if (!options.Value.UseSqlServer || string.IsNullOrWhiteSpace(result.DocumentId))
        {
            return;
        }

        try
        {
            using var hold = DbHold.Open(scopes);
            hold.Db.KnowledgeDocuments.Add(new KnowledgeDocumentEntity
            {
                Id = result.DocumentId,
                FileName = result.FileName,
                Title = result.FileName,
                Vendor = "handbook",
                ChunkCount = result.ChunkCount,
                IndexMode = result.IndexMode,
                SearchIndex = options.Value.AzureSearchIndexName,
                IndexedAt = DateTimeOffset.UtcNow
            });
            await hold.Db.SaveChangesAsync(ct);
        }
        catch
        {
            // The search index is the knowledge store. A SQL metadata miss does not fail the upload.
        }
    }
}
