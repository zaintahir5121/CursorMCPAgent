using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Options;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/handoffs")]
public sealed class HandoffsController(IOptions<SalesBasicOptions> options) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true && !AdminOk())
        {
            return Unauthorized(new { error = "Sign in to read sales handoffs." });
        }

        var root = Path.GetFullPath(Path.Combine(options.Value.AnalyticsPath, "handoff-briefs"));
        if (!Directory.Exists(root))
        {
            return Ok(Array.Empty<object>());
        }

        var files = Directory.GetFiles(root, "*.json")
            .Select(path => new FileInfo(path))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(40);
        var items = new List<JsonElement>();
        foreach (var file in files)
        {
            try
            {
                await using var stream = file.OpenRead();
                items.Add(await JsonSerializer.DeserializeAsync<JsonElement>(stream, cancellationToken: ct));
            }
            catch (JsonException)
            {
                // A damaged brief should not hide the rest of the handoff list.
            }
        }

        return Ok(items);
    }

    private bool AdminOk()
    {
        var expected = options.Value.AdminApiKey;
        if (string.IsNullOrWhiteSpace(expected))
        {
            return false;
        }

        return string.Equals(Request.Headers["X-Admin-Key"].ToString(), expected, StringComparison.Ordinal);
    }
}
