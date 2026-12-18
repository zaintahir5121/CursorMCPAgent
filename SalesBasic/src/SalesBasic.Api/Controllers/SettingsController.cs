using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/settings")]
public sealed class SettingsController(IIntegrationSettings settings) : ControllerBase
{
    /// <summary>Read-only status from appsettings.json / environment (secrets never returned).</summary>
    [HttpGet("integrations")]
    public ActionResult<object> GetIntegrations()
    {
        var view = settings.GetPublicView();
        return Ok(new
        {
            view.PublicBaseUrl,
            view.AllowDemoIntegrations,
            view.SalesforceConfigured,
            view.PlanviewConfigured,
            view.SalesforceLoginUrl,
            view.SalesforceInstanceUrl,
            view.SalesforceCallbackUrl,
            view.PlanviewAuthUrl,
            view.PlanviewTokenUrl,
            view.PlanviewApiBaseUrl,
            view.PlanviewCallbackUrl,
            view.SalesforceClientIdSet,
            view.SalesforceClientSecretSet,
            view.PlanviewClientIdSet,
            view.PlanviewClientSecretSet,
            view.CapabilitiesWhenConnected,
            configSource = "appsettings.json / environment variables (SalesBasic:*)",
            note = "Configure OAuth and Azure OpenAI in SalesBasic/src/SalesBasic.Api/appsettings.json — there is no Settings UI."
        });
    }

    [HttpPost("integrations")]
    public IActionResult SaveIntegrations() =>
        StatusCode(StatusCodes.Status410Gone, new
        {
            error = "Settings UI removed",
            message = "Configure Salesforce, Planview, and Azure OpenAI in appsettings.json under the SalesBasic section (or environment variables). Restart the API after changes."
        });
}
