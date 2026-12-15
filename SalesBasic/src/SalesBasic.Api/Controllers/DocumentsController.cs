using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/documents")]
public sealed class DocumentsController(
    IDocumentIngester ingester,
    IOptions<SalesBasicOptions> options) : ControllerBase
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
            salesforce = o.HasSalesforce,
            graphCalendar = o.HasGraphCalendar,
            chatDeployment = o.EffectiveChatDeployment,
            embeddingDeployment = o.EmbeddingDeployment,
            searchIndex = o.AzureSearchIndexName,
            adminKeyRequired = !string.IsNullOrWhiteSpace(o.AdminApiKey)
        });
    }

    private bool Authorize(string? adminKey)
    {
        var expected = options.Value.AdminApiKey;
        return string.IsNullOrWhiteSpace(expected) ||
               string.Equals(expected, adminKey, StringComparison.Ordinal);
    }
}
