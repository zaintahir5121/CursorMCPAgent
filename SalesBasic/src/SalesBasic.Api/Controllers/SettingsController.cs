using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/settings")]
public sealed class SettingsController(IIntegrationSettings settings) : ControllerBase
{
    [HttpGet("integrations")]
    public ActionResult<IntegrationSettingsPublicView> GetIntegrations() =>
        Ok(settings.GetPublicView());

    /// <summary>Save Salesforce / Planview OAuth app settings from the UI (secrets never returned).</summary>
    [HttpPost("integrations")]
    public async Task<ActionResult<IntegrationSettingsPublicView>> SaveIntegrations(
        [FromBody] IntegrationSettingsDto patch,
        CancellationToken ct = default)
    {
        await settings.SaveAsync(patch, ct);
        return Ok(settings.GetPublicView());
    }
}
