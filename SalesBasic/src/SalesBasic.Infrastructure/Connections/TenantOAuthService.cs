using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Connections;

/// <summary>
/// Multi-customer OAuth: Salesforce login + Entra admin consent + Planview authorize.
/// No username/password storage — each customer admin consents once; tokens are stored per customer.
/// </summary>
public sealed class TenantOAuthService : ITenantOAuthService
{
    private readonly IIntegrationSettings _settings;
    private readonly ICustomerConnectionStore _store;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<TenantOAuthService> _logger;
    private static readonly ConcurrentDictionary<string, PendingOAuth> Pending = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private SalesBasicOptions _options => _settings.Current;

    public TenantOAuthService(
        IIntegrationSettings settings,
        ICustomerConnectionStore store,
        IHttpClientFactory httpClientFactory,
        ILogger<TenantOAuthService> logger)
    {
        _settings = settings;
        _store = store;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public OAuthStartResponse StartSalesforceAdminConsent(OAuthStartRequest request)
    {
        var state = CreateState(TenantProvider.Salesforce, request);
        var redirect = RedirectUri("salesforce");
        if (!_options.HasSalesforceOAuthApp)
        {
            if (_options.AllowDemoIntegrations)
            {
                return new OAuthStartResponse
                {
                    State = state,
                    Provider = "Salesforce",
                    Configured = false,
                    AuthorizeUrl = $"/api/connections/demo?provider=Salesforce&customerKey={Uri.EscapeDataString(request.CustomerKey)}&customerName={Uri.EscapeDataString(request.CustomerName ?? request.CustomerKey)}&loginHint={Uri.EscapeDataString(request.LoginHint ?? "")}",
                    Message = "Salesforce Connected App not configured — demo mode is enabled. For production, set SalesforceClientId/Secret in appsettings.json.",
                    SettingsUrl = "/connect-guide.html",
                    GuideUrl = "/connect-guide.html#salesforce"
                };
            }

            return new OAuthStartResponse
            {
                State = state,
                Provider = "Salesforce",
                Configured = false,
                RequiresSettings = true,
                AuthorizeUrl = string.Empty,
                Message = "Salesforce is **not connected** — Connected App credentials are missing. Set SalesforceClientId, SalesforceClientSecret, SalesforceLoginUrl, and PublicBaseUrl in appsettings.json (SalesBasic section), then restart. Dummy/demo connect is disabled.",
                SettingsUrl = "/connect-guide.html",
                GuideUrl = "/connect-guide.html#salesforce"
            };
        }

        var login = _options.SalesforceLoginUrl.TrimEnd('/');
        var scope = Uri.EscapeDataString(_options.SalesforceOAuthScopes);
        var hint = string.IsNullOrWhiteSpace(request.LoginHint) ? "" : $"&login_hint={Uri.EscapeDataString(request.LoginHint)}";
        var pkce = CreatePkce();
        // Attach PKCE verifier to the pending OAuth state (Salesforce Connected Apps often require it)
        if (Pending.TryGetValue(state, out var pending))
        {
            pending.CodeVerifier = pkce.Verifier;
        }

        // prompt=consent forces admin/org consent without storing passwords
        var url =
            $"{login}/services/oauth2/authorize?response_type=code&client_id={Uri.EscapeDataString(_options.SalesforceClientId)}" +
            $"&redirect_uri={Uri.EscapeDataString(redirect)}&scope={scope}&state={Uri.EscapeDataString(state)}" +
            $"&code_challenge={Uri.EscapeDataString(pkce.Challenge)}&code_challenge_method=S256&prompt=consent{hint}";

        return new OAuthStartResponse
        {
            State = state,
            Provider = "Salesforce",
            Configured = true,
            AuthorizeUrl = url,
            Message = $"Real Salesforce OAuth (PKCE) — callback `{redirect}`. Sign in and Allow; instance URL comes from the token response."
        };
    }

    public OAuthStartResponse StartPlanviewAdminConsent(OAuthStartRequest request)
    {
        var state = CreateState(TenantProvider.Planview, request);
        var redirect = RedirectUri("planview");
        if (!_options.HasPlanviewOAuthApp)
        {
            if (_options.AllowDemoIntegrations)
            {
                return new OAuthStartResponse
                {
                    State = state,
                    Provider = "Planview",
                    Configured = false,
                    AuthorizeUrl = $"/api/connections/demo?provider=Planview&customerKey={Uri.EscapeDataString(request.CustomerKey)}&customerName={Uri.EscapeDataString(request.CustomerName ?? request.CustomerKey)}&loginHint={Uri.EscapeDataString(request.LoginHint ?? "")}",
                    Message = "Planview OAuth app not configured — demo mode is enabled. For production, set PlanviewClientId/Secret in appsettings.json.",
                    SettingsUrl = "/connect-guide.html",
                    GuideUrl = "/connect-guide.html#planview"
                };
            }

            return new OAuthStartResponse
            {
                State = state,
                Provider = "Planview",
                Configured = false,
                RequiresSettings = true,
                AuthorizeUrl = string.Empty,
                Message = "Planview is **not connected** — OAuth app credentials are missing. Set PlanviewClientId, PlanviewClientSecret, and Auth/Token/API URLs in appsettings.json, then restart. Dummy/demo connect is disabled.",
                SettingsUrl = "/connect-guide.html",
                GuideUrl = "/connect-guide.html#planview"
            };
        }

        var scope = Uri.EscapeDataString(_options.PlanviewOAuthScopes);
        var url =
            $"{_options.PlanviewAuthUrl}?response_type=code&client_id={Uri.EscapeDataString(_options.PlanviewClientId)}" +
            $"&redirect_uri={Uri.EscapeDataString(redirect)}&scope={scope}&state={Uri.EscapeDataString(state)}&prompt=consent";

        return new OAuthStartResponse
        {
            State = state,
            Provider = "Planview",
            Configured = true,
            AuthorizeUrl = url,
            Message = $"Real Planview OAuth — callback `{redirect}`. Admin consents once; tokens are stored per customer."
        };
    }

    public OAuthStartResponse StartEntraAdminConsent(OAuthStartRequest request)
    {
        var state = CreateState(TenantProvider.Entra, request);
        if (!_options.HasEntraAdminConsentApp)
        {
            if (_options.AllowDemoIntegrations)
            {
                return new OAuthStartResponse
                {
                    State = state,
                    Provider = "Entra",
                    Configured = false,
                    AuthorizeUrl = $"/api/connections/demo?provider=Entra&customerKey={Uri.EscapeDataString(request.CustomerKey)}&customerName={Uri.EscapeDataString(request.CustomerName ?? request.CustomerKey)}",
                    Message = "Entra app not configured — demo consent available.",
                    SettingsUrl = "/connect-guide.html"
                };
            }

            return new OAuthStartResponse
            {
                State = state,
                Provider = "Entra",
                Configured = false,
                RequiresSettings = true,
                AuthorizeUrl = string.Empty,
                Message = "Entra is **not connected** — set GraphClientId in appsettings.json. Dummy/demo consent is disabled.",
                SettingsUrl = "/connect-guide.html"
            };
        }

        // Multi-tenant admin consent: /organizations or customer tenant id
        var tenant = string.IsNullOrWhiteSpace(request.CustomerKey) || request.CustomerKey.Contains('.')
            ? "organizations"
            : request.CustomerKey;
        var redirect = RedirectUri("entra");
        var url =
            $"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant)}/adminconsent" +
            $"?client_id={Uri.EscapeDataString(_options.GraphClientId)}" +
            $"&redirect_uri={Uri.EscapeDataString(redirect)}" +
            $"&state={Uri.EscapeDataString(state)}";

        return new OAuthStartResponse
        {
            State = state,
            Provider = "Entra",
            Configured = true,
            AuthorizeUrl = url,
            Message = "Customer Entra admin grants consent for Graph calendar/API scopes — no username/password collected by SalesBasic."
        };
    }

    public async Task<CustomerTenantConnection> CompleteSalesforceAsync(string code, string state, CancellationToken ct = default)
    {
        var pending = TakePending(state, TenantProvider.Salesforce);
        var redirect = RedirectUri("salesforce");
        var client = _httpClientFactory.CreateClient(nameof(TenantOAuthService));
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = _options.SalesforceClientId,
            ["client_secret"] = _options.SalesforceClientSecret,
            ["redirect_uri"] = redirect
        };
        if (!string.IsNullOrWhiteSpace(pending.CodeVerifier))
        {
            form["code_verifier"] = pending.CodeVerifier;
        }

        using var content = new FormUrlEncodedContent(form);
        using var res = await client.PostAsync($"{_options.SalesforceLoginUrl.TrimEnd('/')}/services/oauth2/token", content, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Salesforce token exchange failed ({(int)res.StatusCode}): {body}");
        }

        var token = await JsonSerializer.DeserializeAsync<SfToken>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct)
                    ?? throw new InvalidOperationException("Empty Salesforce token");

        var connection = new CustomerTenantConnection
        {
            Provider = TenantProvider.Salesforce,
            AuthMode = ConnectionAuthMode.AdminConsentOAuth,
            CustomerKey = pending.CustomerKey,
            CustomerName = pending.CustomerName ?? pending.CustomerKey,
            LoginHint = pending.LoginHint,
            ConnectedByEmail = pending.LoginHint,
            InstanceUrl = token.InstanceUrl,
            AccessToken = token.AccessToken,
            RefreshToken = token.RefreshToken,
            AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Scopes = _options.SalesforceOAuthScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            AdminConsentGranted = true,
            Status = "Connected"
        };
        await _store.SaveAsync(connection, ct);
        return connection;
    }

    public async Task<CustomerTenantConnection> CompletePlanviewAsync(string code, string state, CancellationToken ct = default)
    {
        var pending = TakePending(state, TenantProvider.Planview);
        var redirect = RedirectUri("planview");
        var client = _httpClientFactory.CreateClient(nameof(TenantOAuthService));
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = _options.PlanviewClientId,
            ["client_secret"] = _options.PlanviewClientSecret,
            ["redirect_uri"] = redirect
        });
        using var res = await client.PostAsync(_options.PlanviewTokenUrl, content, ct);
        res.EnsureSuccessStatusCode();
        var token = await JsonSerializer.DeserializeAsync<GenericToken>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct)
                    ?? throw new InvalidOperationException("Empty Planview token");

        var connection = new CustomerTenantConnection
        {
            Provider = TenantProvider.Planview,
            AuthMode = ConnectionAuthMode.AdminConsentOAuth,
            CustomerKey = pending.CustomerKey,
            CustomerName = pending.CustomerName ?? pending.CustomerKey,
            LoginHint = pending.LoginHint,
            ConnectedByEmail = pending.LoginHint,
            InstanceUrl = _options.PlanviewApiBaseUrl,
            AccessToken = token.AccessToken,
            RefreshToken = token.RefreshToken,
            AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, token.ExpiresIn - 60)),
            Scopes = _options.PlanviewOAuthScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            AdminConsentGranted = true,
            Status = "Connected"
        };
        await _store.SaveAsync(connection, ct);
        return connection;
    }

    public async Task<CustomerTenantConnection> CompleteEntraAsync(string tenant, string state, string? adminConsent, CancellationToken ct = default)
    {
        var pending = TakePending(state, TenantProvider.Entra);
        if (!string.Equals(adminConsent, "True", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(adminConsent, "true", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Entra admin consent was not granted.");
        }

        var connection = new CustomerTenantConnection
        {
            Provider = TenantProvider.Entra,
            AuthMode = ConnectionAuthMode.AdminConsentOAuth,
            CustomerKey = pending.CustomerKey,
            CustomerName = pending.CustomerName ?? pending.CustomerKey,
            TenantId = tenant,
            AdminConsentGranted = true,
            Scopes = _options.EntraAdminConsentScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            Status = "Connected"
        };
        await _store.SaveAsync(connection, ct);
        return connection;
    }

    public async Task<CustomerTenantConnection> ConnectDemoAsync(DemoConnectRequest request, CancellationToken ct = default)
    {
        if (!_options.AllowDemoIntegrations)
        {
            throw new InvalidOperationException(
                "Demo connect is disabled. Configure Salesforce/Planview OAuth in appsettings.json, then use Connect with admin consent.");
        }

        var key = string.IsNullOrWhiteSpace(request.CustomerKey) ? "demo-customer" : request.CustomerKey.Trim().ToLowerInvariant();
        var existing = await _store.FindAsync(request.Provider, key, ct);
        var connection = existing ?? new CustomerTenantConnection { ConnectionId = Guid.NewGuid().ToString("N") };
        connection.Provider = request.Provider;
        connection.AuthMode = ConnectionAuthMode.Demo;
        connection.CustomerKey = key;
        connection.CustomerName = request.CustomerName ?? key;
        connection.LoginHint = request.LoginHint;
        connection.ConnectedByEmail = request.LoginHint;
        connection.TenantId = request.Provider == TenantProvider.Entra ? "demo-tenant" : connection.TenantId;
        connection.InstanceUrl = request.Provider switch
        {
            TenantProvider.Salesforce => "https://demo.my.salesforce.com",
            TenantProvider.Planview => "https://demo.planview.com",
            _ => "https://graph.microsoft.com"
        };
        connection.AccessToken = "demo-access-token";
        connection.RefreshToken = "demo-refresh-token";
        connection.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddDays(7);
        connection.AdminConsentGranted = true;
        connection.Scopes = request.Provider switch
        {
            TenantProvider.Salesforce => ["api", "refresh_token"],
            TenantProvider.Planview => ["entitlements", "usage", "openid"],
            _ => ["https://graph.microsoft.com/.default"]
        };
        connection.Status = "Connected (demo admin consent)";
        connection.ConnectedAt = DateTimeOffset.UtcNow;
        await _store.SaveAsync(connection, ct);
        _logger.LogInformation("Demo admin-consent connection {Provider}/{Customer}", request.Provider, key);
        return connection;
    }

    public async Task<string?> GetAccessTokenAsync(CustomerTenantConnection connection, CancellationToken ct = default)
    {
        if (connection.AuthMode == ConnectionAuthMode.Demo)
        {
            return connection.AccessToken;
        }

        if (!string.IsNullOrWhiteSpace(connection.AccessToken) &&
            connection.AccessTokenExpiresAt is { } exp &&
            exp > DateTimeOffset.UtcNow.AddMinutes(2))
        {
            return connection.AccessToken;
        }

        if (string.IsNullOrWhiteSpace(connection.RefreshToken))
        {
            return connection.AccessToken;
        }

        try
        {
            if (connection.Provider == TenantProvider.Salesforce)
            {
                await RefreshSalesforceAsync(connection, ct);
            }
            else if (connection.Provider == TenantProvider.Planview)
            {
                await RefreshPlanviewAsync(connection, ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Token refresh failed for {Provider}/{Customer}", connection.Provider, connection.CustomerKey);
        }

        return connection.AccessToken;
    }

    private async Task RefreshSalesforceAsync(CustomerTenantConnection connection, CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient(nameof(TenantOAuthService));
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = _options.SalesforceClientId,
            ["client_secret"] = _options.SalesforceClientSecret,
            ["refresh_token"] = connection.RefreshToken!
        });
        using var res = await client.PostAsync($"{_options.SalesforceLoginUrl.TrimEnd('/')}/services/oauth2/token", content, ct);
        res.EnsureSuccessStatusCode();
        var token = await JsonSerializer.DeserializeAsync<SfToken>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct);
        if (token is null)
        {
            return;
        }

        connection.AccessToken = token.AccessToken;
        connection.InstanceUrl ??= token.InstanceUrl;
        connection.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1);
        await _store.SaveAsync(connection, ct);
    }

    private async Task RefreshPlanviewAsync(CustomerTenantConnection connection, CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient(nameof(TenantOAuthService));
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = _options.PlanviewClientId,
            ["client_secret"] = _options.PlanviewClientSecret,
            ["refresh_token"] = connection.RefreshToken!
        });
        using var res = await client.PostAsync(_options.PlanviewTokenUrl, content, ct);
        res.EnsureSuccessStatusCode();
        var token = await JsonSerializer.DeserializeAsync<GenericToken>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct);
        if (token is null)
        {
            return;
        }

        connection.AccessToken = token.AccessToken;
        if (!string.IsNullOrWhiteSpace(token.RefreshToken))
        {
            connection.RefreshToken = token.RefreshToken;
        }

        connection.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, token.ExpiresIn - 60));
        await _store.SaveAsync(connection, ct);
    }

    private string CreateState(TenantProvider provider, OAuthStartRequest request)
    {
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        Pending[state] = new PendingOAuth
        {
            Provider = provider,
            CustomerKey = string.IsNullOrWhiteSpace(request.CustomerKey) ? "unknown" : request.CustomerKey.Trim().ToLowerInvariant(),
            CustomerName = request.CustomerName ?? request.CustomerKey,
            LoginHint = request.LoginHint,
            ReturnUrl = request.ReturnUrl,
            CreatedAt = DateTimeOffset.UtcNow
        };
        return state;
    }

    private static PendingOAuth TakePending(string state, TenantProvider expected)
    {
        if (!Pending.TryRemove(state, out var pending) || pending.Provider != expected)
        {
            throw new InvalidOperationException("Invalid or expired OAuth state.");
        }

        return pending;
    }

    private string RedirectUri(string provider) =>
        $"{_options.PublicBaseUrl.TrimEnd('/')}/api/connections/{provider}/callback";

    /// <summary>RFC 7636 PKCE (S256) — required by many Salesforce Connected Apps.</summary>
    private static (string Verifier, string Challenge) CreatePkce()
    {
        // 32 random bytes → 43-char base64url verifier (within 43–128 length)
        var bytes = RandomNumberGenerator.GetBytes(32);
        var verifier = Base64Url(bytes);
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return (verifier, challenge);
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class PendingOAuth
    {
        public TenantProvider Provider { get; set; }
        public string CustomerKey { get; set; } = string.Empty;
        public string? CustomerName { get; set; }
        public string? LoginHint { get; set; }
        public string? ReturnUrl { get; set; }
        public string? CodeVerifier { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    private sealed class SfToken
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = string.Empty;
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("instance_url")] public string? InstanceUrl { get; set; }
    }

    private sealed class GenericToken
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = string.Empty;
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; } = 3600;
    }
}
