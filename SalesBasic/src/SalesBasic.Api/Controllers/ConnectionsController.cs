using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/connections")]
public sealed class ConnectionsController(
    ITenantOAuthService oauth,
    ICustomerConnectionStore store,
    IPlanviewTenantClient planview,
    IOptions<SalesBasicOptions> options) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConnectionPublicView>>> List(
        [FromQuery] TenantProvider? provider = null,
        CancellationToken ct = default)
    {
        var list = await store.ListAsync(provider, ct);
        return Ok(list.Select(ToPublic).ToList());
    }

    [HttpPost("salesforce/start")]
    public ActionResult<OAuthStartResponse> StartSalesforce([FromBody] OAuthStartRequest request) =>
        Ok(oauth.StartSalesforceAdminConsent(request));

    [HttpPost("planview/start")]
    public ActionResult<OAuthStartResponse> StartPlanview([FromBody] OAuthStartRequest request) =>
        Ok(oauth.StartPlanviewAdminConsent(request));

    [HttpPost("entra/start")]
    public ActionResult<OAuthStartResponse> StartEntra([FromBody] OAuthStartRequest request) =>
        Ok(oauth.StartEntraAdminConsent(request));

    [HttpGet("salesforce/callback")]
    public async Task<IActionResult> SalesforceCallback([FromQuery] string code, [FromQuery] string state, CancellationToken ct = default)
    {
        var conn = await oauth.CompleteSalesforceAsync(code, state, ct);
        return Content(SuccessHtml("Salesforce", conn), "text/html");
    }

    [HttpGet("planview/callback")]
    public async Task<IActionResult> PlanviewCallback([FromQuery] string code, [FromQuery] string state, CancellationToken ct = default)
    {
        var conn = await oauth.CompletePlanviewAsync(code, state, ct);
        return Content(SuccessHtml("Planview", conn), "text/html");
    }

    [HttpGet("entra/callback")]
    public async Task<IActionResult> EntraCallback(
        [FromQuery] string tenant,
        [FromQuery] string state,
        [FromQuery(Name = "admin_consent")] string? adminConsent,
        CancellationToken ct = default)
    {
        var conn = await oauth.CompleteEntraAsync(tenant, state, adminConsent, ct);
        return Content(SuccessHtml("Entra", conn), "text/html");
    }

    /// <summary>Demo admin-consent connect (no password) when OAuth apps are not bound yet.</summary>
    [HttpGet("demo")]
    [HttpPost("demo")]
    public async Task<IActionResult> DemoConnect(
        [FromQuery] TenantProvider provider,
        [FromQuery] string customerKey,
        [FromQuery] string? customerName = null,
        [FromQuery] string? loginHint = null,
        [FromBody] DemoConnectRequest? body = null,
        CancellationToken ct = default)
    {
        var request = body ?? new DemoConnectRequest
        {
            Provider = provider,
            CustomerKey = customerKey,
            CustomerName = customerName,
            LoginHint = loginHint
        };
        if (string.IsNullOrWhiteSpace(request.CustomerKey))
        {
            request.CustomerKey = customerKey;
        }

        if (body is not null && body.Provider != default)
        {
            request.Provider = body.Provider;
        }

        var conn = await oauth.ConnectDemoAsync(request, ct);
        if (HttpMethods.IsGet(Request.Method) ||
            Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            return Content(SuccessHtml(conn.Provider.ToString(), conn), "text/html");
        }

        return Ok(ToPublic(conn));
    }

    [HttpGet("{customerKey}/planview/health")]
    public Task<PlanviewHealthReport> PlanviewHealth(string customerKey, CancellationToken ct = default) =>
        planview.HealthCheckAsync(customerKey, ct);

    [HttpGet("{customerKey}/planview/purchased")]
    public Task<IReadOnlyList<PlanviewEntitlement>> PlanviewPurchased(string customerKey, CancellationToken ct = default) =>
        planview.GetPurchasedAsync(customerKey, ct);

    [HttpGet("{customerKey}/planview/usage")]
    public Task<IReadOnlyList<PlanviewUsageMetric>> PlanviewUsage(string customerKey, CancellationToken ct = default) =>
        planview.GetUsageAsync(customerKey, ct);

    [HttpGet("{customerKey}/planview/snapshot")]
    public Task<PlanviewTenantSnapshot> PlanviewSnapshot(string customerKey, CancellationToken ct = default) =>
        planview.GetSnapshotAsync(customerKey, ct);

    [HttpDelete("{connectionId}")]
    public async Task<IActionResult> Delete(string connectionId, CancellationToken ct = default) =>
        await store.DeleteAsync(connectionId, ct) ? NoContent() : NotFound();

    [HttpGet("status")]
    public ActionResult<object> Status()
    {
        var o = options.Value;
        return Ok(new
        {
            salesforceOAuthApp = o.HasSalesforceOAuthApp,
            planviewOAuthApp = o.HasPlanviewOAuthApp,
            entraAdminConsentApp = o.HasEntraAdminConsentApp,
            publicBaseUrl = o.PublicBaseUrl,
            authMode = "admin-consent-oauth (no username/password stored)",
            multiCustomer = true
        });
    }

    private static ConnectionPublicView ToPublic(CustomerTenantConnection c) => new()
    {
        ConnectionId = c.ConnectionId,
        Provider = c.Provider,
        AuthMode = c.AuthMode,
        CustomerKey = c.CustomerKey,
        CustomerName = c.CustomerName,
        TenantId = c.TenantId,
        InstanceUrl = c.InstanceUrl,
        LoginHint = c.LoginHint,
        ConnectedByEmail = c.ConnectedByEmail,
        AdminConsentGranted = c.AdminConsentGranted,
        ConnectedAt = c.ConnectedAt,
        Status = c.Status,
        HasRefreshToken = !string.IsNullOrWhiteSpace(c.RefreshToken)
    };

    private static string SuccessHtml(string provider, CustomerTenantConnection conn)
    {
        var safeProvider = System.Net.WebUtility.HtmlEncode(provider);
        var safeName = System.Net.WebUtility.HtmlEncode(conn.CustomerName);
        var safeKey = System.Net.WebUtility.HtmlEncode(conn.CustomerKey);
        var safeMode = System.Net.WebUtility.HtmlEncode(conn.AuthMode.ToString());
        var jsProvider = System.Text.Json.JsonSerializer.Serialize(provider);
        var jsKey = System.Text.Json.JsonSerializer.Serialize(conn.CustomerKey);
        return "<!DOCTYPE html><html><head><title>Connected</title>"
               + "<style>body{font-family:Manrope,system-ui,sans-serif;padding:40px;background:#f0f2fe;color:#14213d}"
               + ".card{background:#fff;border-radius:16px;padding:24px;max-width:520px;box-shadow:0 12px 40px rgba(31,80,175,.15)}"
               + "a{color:#1f50af}</style></head><body><div class=\"card\">"
               + "<h1>" + safeProvider + " connected</h1>"
               + "<p>Customer <strong>" + safeName + "</strong> (" + safeKey + ") granted admin consent.</p>"
               + "<p>Mode: " + safeMode + ". SalesBasic will use this customer's APIs automatically — no password stored.</p>"
               + "<p><a href=\"/#tenants\">Back to tenant connections</a></p></div>"
               + "<script>try{window.opener&&window.opener.postMessage({type:'salesbasic-connected',provider:"
               + jsProvider + ",customerKey:" + jsKey + "},'*');}catch(e){}"
               + "setTimeout(function(){location.href='/#tenants';},1200);</script></body></html>";
    }
}
