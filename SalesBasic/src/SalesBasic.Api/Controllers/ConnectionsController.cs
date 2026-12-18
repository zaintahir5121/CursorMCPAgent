using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/connections")]
public sealed class ConnectionsController(
    ITenantOAuthService oauth,
    ICustomerConnectionStore store,
    IPlanviewTenantClient planview,
    ISalesforceCustomerLookup salesforce,
    IIntegrationSettings settings,
    ISalesNotifier notifier) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ConnectionPublicView>>> List(
        [FromQuery] TenantProvider? provider = null,
        CancellationToken ct = default)
    {
        var list = await store.ListAsync(provider, ct);
        if (!settings.Current.AllowDemoIntegrations)
        {
            list = list.Where(c => c.AuthMode != ConnectionAuthMode.Demo).ToList();
        }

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
    public async Task<IActionResult> SalesforceCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        [FromQuery(Name = "error_description")] string? errorDescription,
        CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(error))
        {
            return Content(ErrorHtml("Salesforce", error, errorDescription), "text/html");
        }

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
        {
            return Content(ErrorHtml("Salesforce", "invalid_request", "Missing authorization code or state."), "text/html");
        }

        try
        {
            var conn = await oauth.CompleteSalesforceAsync(code, state, ct);
            await NotifyConnectedAsync(conn, ct);
            return Content(SuccessHtml("Salesforce", conn), "text/html");
        }
        catch (Exception ex)
        {
            return Content(ErrorHtml("Salesforce", "token_exchange_failed", ex.Message), "text/html");
        }
    }

    [HttpGet("planview/callback")]
    public async Task<IActionResult> PlanviewCallback([FromQuery] string code, [FromQuery] string state, CancellationToken ct = default)
    {
        var conn = await oauth.CompletePlanviewAsync(code, state, ct);
        await NotifyConnectedAsync(conn, ct);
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

    /// <summary>Demo connect — disabled unless AllowDemoIntegrations is explicitly enabled.</summary>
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
        if (!settings.Current.AllowDemoIntegrations)
        {
            return BadRequest(new
            {
                error = "Demo connect is disabled. Configure real Salesforce/Planview OAuth in Settings, then use Connect (admin consent). No demo access/refresh tokens are issued."
            });
        }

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

    /// <summary>Live Salesforce REST health: userinfo + record counts (proves real API access).</summary>
    [HttpGet("{customerKey}/salesforce/health")]
    public Task<SalesforceHealthReport> SalesforceHealth(string customerKey, CancellationToken ct = default) =>
        salesforce.HealthCheckAsync(customerKey, ct);

    [HttpGet("{customerKey}/salesforce/health/recommend")]
    public async Task<SalesHealthAdvice> SalesforceHealthAdvice(string customerKey, CancellationToken ct = default)
    {
        var report = await salesforce.HealthCheckAsync(customerKey, ct);
        var advice = SalesforceHealthAdvisor.Advise(report, report.Healthy || report.Status is not "NotConnected");
        await notifier.NotifyEventAsync(new SalesTeamAlert
        {
            Kind = "health",
            Title = $"Health recommendation · {customerKey}",
            Body = string.Join(" ", advice.Problems.Take(2)),
            CustomerKey = customerKey
        }, ct);
        return advice;
    }

    [HttpGet("{customerKey}/salesforce/snapshot")]
    public Task<SalesforceTenantSnapshot> SalesforceSnapshot(string customerKey, CancellationToken ct = default) =>
        salesforce.GetSnapshotAsync(customerKey, ct);

    /// <summary>Fetch live rows: accounts | contacts | opportunities | leads | users.</summary>
    [HttpGet("{customerKey}/salesforce/{resource}")]
    public Task<SalesforceFetchResult> SalesforceFetch(
        string customerKey,
        string resource,
        [FromQuery] int limit = 10,
        CancellationToken ct = default) =>
        salesforce.FetchAsync(customerKey, resource, limit, ct);

    [HttpDelete("{connectionId}")]
    public async Task<IActionResult> Delete(string connectionId, CancellationToken ct = default) =>
        await store.DeleteAsync(connectionId, ct) ? NoContent() : NotFound();

    [HttpGet("status")]
    public ActionResult<object> Status()
    {
        var o = settings.Current;
        var view = settings.GetPublicView();
        return Ok(new
        {
            salesforceOAuthApp = o.HasSalesforceOAuthApp,
            planviewOAuthApp = o.HasPlanviewOAuthApp,
            entraAdminConsentApp = o.HasEntraAdminConsentApp,
            publicBaseUrl = o.PublicBaseUrl,
            allowDemoIntegrations = o.AllowDemoIntegrations,
            salesforceCallbackUrl = view.SalesforceCallbackUrl,
            planviewCallbackUrl = view.PlanviewCallbackUrl,
            salesforceLoginUrl = o.SalesforceLoginUrl,
            salesforceInstanceUrl = o.SalesforceInstanceUrl,
            authMode = "admin-consent-oauth (no username/password; no demo tokens unless AllowDemoIntegrations)",
            multiCustomer = true,
            capabilitiesWhenConnected = view.CapabilitiesWhenConnected,
            calendly = o.HasCalendly,
            teams = !string.IsNullOrWhiteSpace(o.TeamsWebhookUrl),
            companyModel = o.HasAzureOpenAi,
            knowledgeIndex = o.HasAzureSearch,
            graphMail = o.HasGraphCalendar || !string.IsNullOrWhiteSpace(o.SalesOutboundFromEmail),
            sql = o.SqlServerStatus
        });
    }

    private Task NotifyConnectedAsync(CustomerTenantConnection conn, CancellationToken ct) =>
        notifier.NotifyEventAsync(new SalesTeamAlert
        {
            Kind = "connect",
            Title = $"{conn.Provider} connected",
            Body = $"{conn.CustomerName} ({conn.CustomerKey}) is connected. Status {conn.Status}.",
            CustomerKey = conn.CustomerKey,
            CustomerName = conn.CustomerName
        }, ct);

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
        // Notify the original chat tab (postMessage + BroadcastChannel + localStorage), then close this popup.
        // Do NOT navigate this window to "/" — that opened a second chat and looked like "another window".
        return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/><title>Connected — return to chat</title>"
               + "<style>body{font-family:Manrope,system-ui,sans-serif;padding:40px;background:#f0f2fe;color:#14213d;margin:0}"
               + ".card{background:#fff;border-radius:16px;padding:24px;max-width:480px;margin:10vh auto;box-shadow:0 12px 40px rgba(31,80,175,.15);text-align:center}"
               + "h1{font-size:1.35rem;margin:0 0 10px;color:#1f50af}p{line-height:1.5;color:#5b6b8c}"
               + ".ok{display:inline-grid;place-items:center;width:56px;height:56px;border-radius:50%;background:#e8f8ef;color:#1a7f4b;font-size:1.6rem;margin-bottom:12px}"
               + "button{margin-top:8px;border:0;border-radius:12px;padding:12px 18px;background:#1f50af;color:#fff;font-weight:700;cursor:pointer}"
               + "</style></head><body><div class=\"card\">"
               + "<div class=\"ok\" aria-hidden=\"true\">✓</div>"
               + "<h1>" + safeProvider + " connected</h1>"
               + "<p><strong>" + safeName + "</strong> (" + safeKey + ") · " + safeMode + "</p>"
               + "<p id=\"hint\">Returning you to the SalesBasic chat…</p>"
               + "<button type=\"button\" id=\"closeBtn\" hidden>Close this window</button>"
               + "</div><script>(function(){"
               + "var payload={type:'salesbasic-connected',provider:" + jsProvider + ",customerKey:" + jsKey + "};"
               + "try{localStorage.setItem('salesbasic.pendingConnection',JSON.stringify(payload));}catch(e){}"
               + "try{new BroadcastChannel('salesbasic-oauth').postMessage(payload);}catch(e){}"
               + "try{if(window.opener&&!window.opener.closed){window.opener.postMessage(payload,'*');try{window.opener.focus();}catch(e){}}}catch(e){}"
               + "setTimeout(function(){try{window.close();}catch(e){}"
               + "var h=document.getElementById('hint');var b=document.getElementById('closeBtn');"
               + "if(h)h.textContent='Connected. Close this window — your original chat tab has the confirmation.';"
               + "if(b){b.hidden=false;b.onclick=function(){window.close();};}"
               + "},500);"
               + "})();</script></body></html>";
    }

    private static string ErrorHtml(string provider, string error, string? description)
    {
        var safeProvider = System.Net.WebUtility.HtmlEncode(provider);
        var safeError = System.Net.WebUtility.HtmlEncode(error);
        var safeDesc = System.Net.WebUtility.HtmlEncode(description ?? "");
        return "<!DOCTYPE html><html><head><title>Connect failed</title>"
               + "<style>body{font-family:Manrope,system-ui,sans-serif;padding:40px;background:#f0f2fe;color:#14213d}"
               + ".card{background:#fff;border-radius:16px;padding:24px;max-width:560px;box-shadow:0 12px 40px rgba(31,80,175,.15)}"
               + "a{color:#1f50af} code{background:#eef1fb;padding:2px 6px;border-radius:4px}</style></head><body><div class=\"card\">"
               + "<h1>" + safeProvider + " connect failed</h1>"
               + "<p><code>" + safeError + "</code></p>"
               + "<p>" + safeDesc + "</p>"
               + "<p>For <code>missing required code challenge</code>, restart SalesBasic so PKCE is enabled, then Connect again. "
               + "Also confirm Public Base URL in Settings matches the port you run (e.g. <code>http://localhost:5283</code>) and the Connected App callback URL.</p>"
               + "<p><button type=\"button\" onclick=\"try{if(window.opener&amp;&amp;!window.opener.closed){window.opener.focus();window.close();}else{location.href='/';}}catch(e){location.href='/';}\">Back to chat</button> · "
               + "<a href=\"/connect-guide.html#salesforce\">Connect guide</a></p>"
               + "</div></body></html>";
    }
}
