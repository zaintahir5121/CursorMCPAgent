using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;
using SalesBasic.Infrastructure.Connections;
using SalesBasic.Infrastructure.Knowledge;

namespace SalesBasic.Infrastructure.Crm;

public sealed class SalesforceCustomerLookup : ISalesforceCustomerLookup
{
    private readonly IIntegrationSettings _settings;
    private readonly ICustomerConnectionStore _connections;
    private readonly TenantOAuthService _oauth;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SalesforceCustomerLookup> _logger;
    private readonly IReadOnlyList<SampleCustomer> _samples;
    private string? _accessToken;
    private string? _instanceUrl;
    private DateTimeOffset _tokenExpires = DateTimeOffset.MinValue;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);

    private SalesBasicOptions _options => _settings.Current;

    public SalesforceCustomerLookup(
        IIntegrationSettings settings,
        ICustomerConnectionStore connections,
        TenantOAuthService oauth,
        IHttpClientFactory httpClientFactory,
        ILogger<SalesforceCustomerLookup> logger)
    {
        _settings = settings;
        _connections = connections;
        _oauth = oauth;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        var root = FileKnowledgeSearch.ResolveDataRoot(_options.DataPath);
        var path = Path.Combine(root, "samples", "salesforce-customers.json");
        _samples = File.Exists(path)
            ? JsonSerializer.Deserialize<List<SampleCustomer>>(File.ReadAllText(path), JsonOpts) ?? []
            : [];
    }

    public async Task<SalesforceCustomerContext> LookupAsync(string? email, string? company, string? domainHint = null, CancellationToken ct = default)
    {
        // Prefer a real per-customer admin-consent connection (never demo tokens).
        var key = domainHint
                  ?? (email is not null && email.Contains('@') ? email.Split('@')[^1] : null)
                  ?? company;
        if (!string.IsNullOrWhiteSpace(key))
        {
            var conn = await _connections.FindAsync(TenantProvider.Salesforce, key, ct);
            if (conn is { AuthMode: ConnectionAuthMode.AdminConsentOAuth })
            {
                try
                {
                    var live = await LookupWithConnectionAsync(conn, email, company, domainHint, ct);
                    if (live.Found)
                    {
                        return live;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Salesforce per-customer lookup failed for {Customer}", key);
                    return new SalesforceCustomerContext
                    {
                        Found = false,
                        Summary = $"Salesforce connected for `{key}` but live API lookup failed: {ex.Message}",
                        Source = "salesforce-api"
                    };
                }
            }

            if (conn is { AuthMode: ConnectionAuthMode.Demo } && !_options.AllowDemoIntegrations)
            {
                return new SalesforceCustomerContext
                {
                    Found = false,
                    Summary = $"Salesforce is **not connected** for `{key}` (demo token rejected). Reconnect with real admin consent after saving Connected App credentials in Settings.",
                    Source = "none"
                };
            }
        }

        if (_options.HasSalesforce)
        {
            try
            {
                var live = await LookupLiveAsync(email, company, domainHint, ct);
                if (live.Found)
                {
                    return live;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Salesforce global lookup failed");
                if (!_options.AllowDemoIntegrations)
                {
                    return new SalesforceCustomerContext
                    {
                        Found = false,
                        Summary = $"Salesforce API error (no dummy data): {ex.Message}",
                        Source = "none"
                    };
                }
            }
        }

        if (_options.AllowDemoIntegrations)
        {
            return LookupSample(email, company, domainHint);
        }

        return new SalesforceCustomerContext
        {
            Found = false,
            Summary = "Salesforce is **not connected**. Configure the Connected App in Settings, then Connect Salesforce with admin consent. Advisory answers still use RAG knowledge until then.",
            Source = "none"
        };
    }

    private async Task<SalesforceCustomerContext> LookupWithConnectionAsync(
        CustomerTenantConnection connection,
        string? email,
        string? company,
        string? domainHint,
        CancellationToken ct)
    {
        var token = await _oauth.GetAccessTokenAsync(connection, ct);
        if (string.IsNullOrWhiteSpace(token) || token.StartsWith("demo-", StringComparison.OrdinalIgnoreCase))
        {
            return new SalesforceCustomerContext
            {
                Found = false,
                Summary = "Salesforce access token missing or demo — reconnect with real admin consent.",
                Source = "none"
            };
        }

        _accessToken = token;
        _instanceUrl = connection.InstanceUrl ?? _options.SalesforceInstanceUrl;
        _tokenExpires = connection.AccessTokenExpiresAt ?? DateTimeOffset.UtcNow.AddMinutes(20);
        return await LookupLiveAsync(email, company, domainHint, ct);
    }

    private SalesforceCustomerContext LookupSample(string? email, string? company, string? domainHint)
    {
        var domain = domainHint;
        if (string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(email) && email.Contains('@'))
        {
            domain = email.Split('@')[^1];
        }

        var hit = _samples.FirstOrDefault(s =>
            (!string.IsNullOrWhiteSpace(email) && s.ContactEmail.Equals(email, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(company) && s.AccountName.Equals(company, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(domain) && s.Domain.Equals(domain, StringComparison.OrdinalIgnoreCase)));

        if (hit is null)
        {
            return new SalesforceCustomerContext
            {
                Found = false,
                Summary = "No matching Salesforce account in sample CRM index.",
                Source = "none"
            };
        }

        return ToContext(hit, "file-sample");
    }

    private async Task<SalesforceCustomerContext> LookupLiveAsync(string? email, string? company, string? domainHint, CancellationToken ct)
    {
        await EnsureTokenAsync(ct);
        var client = _httpClientFactory.CreateClient(nameof(SalesforceCustomerLookup));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

        SfContact? contact = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var soql = $"SELECT Id, Name, Email, AccountId, Account.Name, Account.Type, Account.Industry, Account.Owner.Name FROM Contact WHERE Email = '{Escape(email)}' LIMIT 1";
            contact = await QueryFirstAsync<SfContact>(client, soql, ct);
        }

        SfAccount? account = contact?.Account;
        if (account is null && !string.IsNullOrWhiteSpace(company))
        {
            var soql = $"SELECT Id, Name, Type, Industry, Owner.Name FROM Account WHERE Name = '{Escape(company)}' LIMIT 1";
            account = await QueryFirstAsync<SfAccount>(client, soql, ct);
        }

        if (account is null && !string.IsNullOrWhiteSpace(domainHint))
        {
            var soql = $"SELECT Id, Name, Type, Industry, Owner.Name FROM Account WHERE Website LIKE '%{Escape(domainHint)}%' LIMIT 1";
            account = await QueryFirstAsync<SfAccount>(client, soql, ct);
        }

        if (account is null && contact is null)
        {
            return new SalesforceCustomerContext { Found = false, Source = "salesforce-api", Summary = "No Salesforce match." };
        }

        account ??= new SfAccount { Id = contact!.AccountId, Name = contact.Account?.Name ?? company };
        var oppSoql = $"SELECT Id, Name, Amount, IsClosed, IsWon, StageName FROM Opportunity WHERE AccountId = '{Escape(account.Id!)}' ORDER BY LastModifiedDate DESC LIMIT 10";
        var opps = await QueryAllAsync<SfOpportunity>(client, oppSoql, ct);
        var open = opps.Where(o => o.IsClosed != true).ToList();
        var lost = opps.Where(o => o.IsClosed == true && o.IsWon != true).Select(o => o.Name ?? "Opportunity").ToList();
        var isCustomer = string.Equals(account.Type, "Customer", StringComparison.OrdinalIgnoreCase)
                         || opps.Any(o => o.IsWon == true);

        var ctx = new SalesforceCustomerContext
        {
            Found = true,
            AccountId = account.Id,
            AccountName = account.Name,
            AccountType = account.Type,
            Industry = account.Industry,
            OwnerName = account.Owner?.Name ?? contact?.Account?.Owner?.Name,
            ContactId = contact?.Id,
            ContactName = contact?.Name,
            ContactEmail = contact?.Email ?? email,
            OpenOpportunityCount = open.Count,
            OpenPipelineAmount = open.Sum(o => o.Amount ?? 0),
            RecentOpportunityNames = open.Select(o => o.Name ?? "Opportunity").Take(5).ToList(),
            ClosedLostNames = lost.Take(5).ToList(),
            IsExistingCustomer = isCustomer,
            Source = "salesforce-api"
        };
        ctx.Summary = BuildSummary(ctx);
        return ctx;
    }

    internal async Task EnsureTokenAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _tokenExpires)
        {
            return;
        }

        await _tokenGate.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _tokenExpires)
            {
                return;
            }

            var client = _httpClientFactory.CreateClient(nameof(SalesforceCustomerLookup));
            var login = _options.SalesforceLoginUrl.TrimEnd('/');
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = _options.SalesforceClientId,
                ["client_secret"] = _options.SalesforceClientSecret,
                ["refresh_token"] = _options.SalesforceRefreshToken
            });
            using var res = await client.PostAsync($"{login}/services/oauth2/token", content, ct);
            res.EnsureSuccessStatusCode();
            var token = await JsonSerializer.DeserializeAsync<TokenResponse>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct)
                        ?? throw new InvalidOperationException("Empty Salesforce token response");
            _accessToken = token.AccessToken;
            _instanceUrl = string.IsNullOrWhiteSpace(_options.SalesforceInstanceUrl) ? token.InstanceUrl : _options.SalesforceInstanceUrl;
            _tokenExpires = DateTimeOffset.UtcNow.AddMinutes(50);
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    internal string? AccessToken => _accessToken;
    internal string InstanceUrl => (_instanceUrl ?? _options.SalesforceInstanceUrl).TrimEnd('/');

    private async Task<T?> QueryFirstAsync<T>(HttpClient client, string soql, CancellationToken ct)
    {
        var rows = await QueryAllAsync<T>(client, soql, ct);
        return rows.FirstOrDefault();
    }

    private async Task<List<T>> QueryAllAsync<T>(HttpClient client, string soql, CancellationToken ct)
    {
        var url = $"{InstanceUrl}/services/data/v59.0/query?q={Uri.EscapeDataString(soql)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        using var res = await client.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        var payload = await JsonSerializer.DeserializeAsync<QueryResponse<T>>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct);
        return payload?.Records ?? [];
    }

    public async Task<SalesforceHealthReport> HealthCheckAsync(string customerKey, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var key = NormalizeKey(customerKey);
        var conn = await _connections.FindAsync(TenantProvider.Salesforce, key, ct);
        if (conn is null || (conn.AuthMode == ConnectionAuthMode.Demo && !_options.AllowDemoIntegrations))
        {
            return new SalesforceHealthReport
            {
                Healthy = false,
                CustomerKey = key,
                Status = "NotConnected",
                Source = "none",
                Error = "Salesforce is not connected for this customer. Connect with real admin consent first.",
                LatencyMs = (int)sw.ElapsedMilliseconds,
                Checks = ["connection missing or demo rejected"]
            };
        }

        if (conn.AuthMode == ConnectionAuthMode.Demo)
        {
            if (!_options.AllowDemoIntegrations)
            {
                return new SalesforceHealthReport
                {
                    Healthy = false,
                    CustomerKey = key,
                    CustomerName = conn.CustomerName,
                    Status = "DemoOnly",
                    Source = "none",
                    Error = "Demo connection cannot call the real Salesforce REST API.",
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    Checks = ["demo token blocked for live REST"]
                };
            }

            var sample = FindSampleForKey(key, conn.CustomerName);
            return new SalesforceHealthReport
            {
                Healthy = true,
                CustomerKey = key,
                CustomerName = conn.CustomerName ?? sample?.AccountName ?? key,
                OrganizationName = sample?.AccountName ?? conn.CustomerName ?? key,
                OrganizationId = sample?.AccountId ?? $"demo-{key}",
                UserName = "Demo Admin",
                UserEmail = conn.LoginHint ?? "demo@example.com",
                InstanceUrl = conn.InstanceUrl ?? $"https://{key}.my.salesforce.com",
                Status = "DemoHealthy",
                Source = "demo",
                LatencyMs = (int)sw.ElapsedMilliseconds,
                RecordCounts = new Dictionary<string, int>
                {
                    ["Account"] = sample is null ? 1 : 1,
                    ["Contact"] = sample is null ? 0 : 1,
                    ["Opportunity"] = sample?.OpenOpportunityCount ?? 0,
                    ["Lead"] = 0
                },
                Checks = ["AllowDemoIntegrations sample health (not live REST)"]
            };
        }

        try
        {
            var (client, instance) = await CreateAuthedClientAsync(conn, ct);
            var checks = new List<string>();

            using var identityReq = new HttpRequestMessage(HttpMethod.Get, $"{instance}/services/oauth2/userinfo");
            using var identityRes = await client.SendAsync(identityReq, ct);
            var identityBody = await identityRes.Content.ReadAsStringAsync(ct);
            if (!identityRes.IsSuccessStatusCode)
            {
                return new SalesforceHealthReport
                {
                    Healthy = false,
                    CustomerKey = key,
                    CustomerName = conn.CustomerName,
                    InstanceUrl = instance,
                    Status = "AuthFailed",
                    Source = "salesforce-api",
                    Error = $"userinfo {(int)identityRes.StatusCode}: {TrimErr(identityBody)}",
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    Checks = ["Bearer token rejected by /services/oauth2/userinfo"]
                };
            }

            using var identityDoc = JsonDocument.Parse(identityBody);
            var root = identityDoc.RootElement;
            checks.Add("userinfo OK");

            var counts = new Dictionary<string, int>();
            foreach (var (label, soql) in new (string, string)[]
                     {
                         ("Account", "SELECT COUNT() FROM Account"),
                         ("Contact", "SELECT COUNT() FROM Contact"),
                         ("Opportunity", "SELECT COUNT() FROM Opportunity"),
                         ("Lead", "SELECT COUNT() FROM Lead")
                     })
            {
                try
                {
                    counts[label] = await CountAsync(client, instance, soql, ct);
                    checks.Add($"{label} COUNT OK ({counts[label]})");
                }
                catch (Exception ex)
                {
                    checks.Add($"{label} COUNT failed: {ex.Message}");
                }
            }

            sw.Stop();
            return new SalesforceHealthReport
            {
                Healthy = true,
                CustomerKey = key,
                CustomerName = conn.CustomerName,
                InstanceUrl = instance,
                OrganizationId = GetJsonString(root, "organization_id"),
                OrganizationName = GetJsonString(root, "organization_name") ?? GetJsonString(root, "name"),
                UserId = GetJsonString(root, "user_id"),
                UserName = GetJsonString(root, "preferred_username") ?? GetJsonString(root, "name"),
                UserEmail = GetJsonString(root, "email"),
                Status = "Connected",
                Source = "salesforce-api",
                LatencyMs = (int)sw.ElapsedMilliseconds,
                Checks = checks,
                RecordCounts = counts
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Salesforce health check failed for {Customer}", key);
            return new SalesforceHealthReport
            {
                Healthy = false,
                CustomerKey = key,
                CustomerName = conn.CustomerName,
                InstanceUrl = conn.InstanceUrl,
                Status = "Error",
                Source = "salesforce-api",
                Error = ex.Message,
                LatencyMs = (int)sw.ElapsedMilliseconds,
                Checks = ["exception calling Salesforce REST"]
            };
        }
    }

    public async Task<SalesforceFetchResult> FetchAsync(string customerKey, string resource, int limit = 10, CancellationToken ct = default)
    {
        var key = NormalizeKey(customerKey);
        var take = Math.Clamp(limit, 1, 50);
        var resourceKey = (resource ?? "accounts").Trim().ToLowerInvariant();

        var conn = await _connections.FindAsync(TenantProvider.Salesforce, key, ct);
        if (conn is null)
        {
            return new SalesforceFetchResult
            {
                Ok = false,
                CustomerKey = key,
                Resource = resourceKey,
                Source = "none",
                Error = "Salesforce is not connected with a real admin-consent token for this customer.",
                Summary = "Not connected — open Connect Salesforce first."
            };
        }

        if (conn.AuthMode == ConnectionAuthMode.Demo)
        {
            if (!_options.AllowDemoIntegrations)
            {
                return new SalesforceFetchResult
                {
                    Ok = false,
                    CustomerKey = key,
                    Resource = resourceKey,
                    Source = "none",
                    Error = "Demo connection blocked — set AllowDemoIntegrations or use real admin consent.",
                    Summary = "Demo not allowed for live CRM fetch."
                };
            }

            return BuildDemoFetch(key, resourceKey, take, conn);
        }

        if (conn.AuthMode != ConnectionAuthMode.AdminConsentOAuth)
        {
            return new SalesforceFetchResult
            {
                Ok = false,
                CustomerKey = key,
                Resource = resourceKey,
                Source = "none",
                Error = "Salesforce is not connected with a real admin-consent token for this customer.",
                Summary = "Not connected — open Connect Salesforce first."
            };
        }

        var soql = resourceKey switch
        {
            "accounts" or "account" =>
                $"SELECT Id, Name, Type, Industry, Website, Owner.Name FROM Account ORDER BY LastModifiedDate DESC LIMIT {take}",
            "contacts" or "contact" =>
                $"SELECT Id, Name, Email, Title, Account.Name FROM Contact ORDER BY LastModifiedDate DESC LIMIT {take}",
            "opportunities" or "opportunity" or "opps" =>
                $"SELECT Id, Name, StageName, Amount, IsClosed, IsWon, Account.Name FROM Opportunity ORDER BY LastModifiedDate DESC LIMIT {take}",
            "leads" or "lead" =>
                $"SELECT Id, Name, Company, Email, Status, LeadSource FROM Lead ORDER BY LastModifiedDate DESC LIMIT {take}",
            "users" or "user" =>
                $"SELECT Id, Name, Username, Email, Profile.Name FROM User WHERE IsActive = true ORDER BY LastLoginDate DESC NULLS LAST LIMIT {take}",
            _ => null
        };

        if (soql is null)
        {
            return new SalesforceFetchResult
            {
                Ok = false,
                CustomerKey = key,
                Resource = resourceKey,
                Source = "none",
                Error = "Unknown resource. Use accounts, contacts, opportunities, leads, or users.",
                Summary = "Supported: accounts · contacts · opportunities · leads · users"
            };
        }

        try
        {
            var (client, instance) = await CreateAuthedClientAsync(conn, ct);
            var url = $"{instance}/services/data/v59.0/query?q={Uri.EscapeDataString(soql)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var res = await client.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                return new SalesforceFetchResult
                {
                    Ok = false,
                    CustomerKey = key,
                    Resource = resourceKey,
                    Source = "salesforce-api",
                    InstanceUrl = instance,
                    Soql = soql,
                    Error = $"query {(int)res.StatusCode}: {TrimErr(body)}",
                    Summary = "Salesforce SOQL failed — check Connected App scopes include `api`."
                };
            }

            using var doc = JsonDocument.Parse(body);
            var total = doc.RootElement.TryGetProperty("totalSize", out var ts) ? ts.GetInt32() : 0;
            var records = new List<SalesforceRecordRow>();
            if (doc.RootElement.TryGetProperty("records", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var row in arr.EnumerateArray())
                {
                    records.Add(MapRecord(row, resourceKey));
                }
            }

            return new SalesforceFetchResult
            {
                Ok = true,
                CustomerKey = key,
                Resource = resourceKey,
                Source = "salesforce-api",
                InstanceUrl = instance,
                Soql = soql,
                TotalSize = total,
                Records = records,
                Summary = $"Live Salesforce {resourceKey}: {records.Count} row(s) from `{instance}` (totalSize={total})."
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Salesforce fetch {Resource} failed for {Customer}", resourceKey, key);
            return new SalesforceFetchResult
            {
                Ok = false,
                CustomerKey = key,
                Resource = resourceKey,
                Source = "salesforce-api",
                Soql = soql,
                Error = ex.Message,
                Summary = $"Fetch failed: {ex.Message}"
            };
        }
    }

    public async Task<SalesforceTenantSnapshot> GetSnapshotAsync(string customerKey, CancellationToken ct = default)
    {
        var health = await HealthCheckAsync(customerKey, ct);
        if (!health.Healthy)
        {
            return new SalesforceTenantSnapshot
            {
                Found = false,
                CustomerKey = NormalizeKey(customerKey),
                Health = health,
                Source = health.Source,
                Summary = health.Error ?? "Salesforce not healthy."
            };
        }

        var accounts = await FetchAsync(customerKey, "accounts", 5, ct);
        var contacts = await FetchAsync(customerKey, "contacts", 5, ct);
        var opps = await FetchAsync(customerKey, "opportunities", 5, ct);
        var leads = await FetchAsync(customerKey, "leads", 5, ct);

        return new SalesforceTenantSnapshot
        {
            Found = true,
            CustomerKey = health.CustomerKey,
            Health = health,
            Accounts = accounts.Records,
            Contacts = contacts.Records,
            Opportunities = opps.Records,
            Leads = leads.Records,
            Source = "salesforce-api",
            Summary =
                $"Salesforce live for `{health.CustomerKey}` as {health.UserName ?? health.UserEmail} @ {health.InstanceUrl}. " +
                $"Counts: Acc {health.RecordCounts.GetValueOrDefault("Account")} · " +
                $"Con {health.RecordCounts.GetValueOrDefault("Contact")} · " +
                $"Opp {health.RecordCounts.GetValueOrDefault("Opportunity")} · " +
                $"Lead {health.RecordCounts.GetValueOrDefault("Lead")}."
        };
    }

    private async Task<(HttpClient Client, string Instance)> CreateAuthedClientAsync(CustomerTenantConnection connection, CancellationToken ct)
    {
        var token = await _oauth.GetAccessTokenAsync(connection, ct);
        if (string.IsNullOrWhiteSpace(token) || token.StartsWith("demo-", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("No real Salesforce access token. Reconnect with admin consent.");
        }

        var instance = (connection.InstanceUrl ?? _options.SalesforceInstanceUrl ?? "").TrimEnd('/');
        if (string.IsNullOrWhiteSpace(instance))
        {
            throw new InvalidOperationException("Missing Salesforce instance URL on the connection. Reconnect so OAuth can return instance_url.");
        }

        var client = _httpClientFactory.CreateClient(nameof(SalesforceCustomerLookup));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, instance);
    }

    private async Task<int> CountAsync(HttpClient client, string instance, string soql, CancellationToken ct)
    {
        var url = $"{instance}/services/data/v59.0/query?q={Uri.EscapeDataString(soql)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        using var res = await client.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.TryGetProperty("totalSize", out var ts) ? ts.GetInt32() : 0;
    }

    private static SalesforceRecordRow MapRecord(JsonElement row, string resource)
    {
        var id = GetJsonString(row, "Id") ?? "";
        var name = GetJsonString(row, "Name") ?? id;
        var fields = new Dictionary<string, string?>();
        foreach (var prop in row.EnumerateObject())
        {
            if (prop.Name is "attributes" or "Id" or "Name") continue;
            fields[prop.Name] = FlattenJson(prop.Value);
        }

        var extra = resource switch
        {
            "accounts" => JoinFields(fields, "Type", "Industry"),
            "contacts" => JoinFields(fields, "Email", "Title"),
            "opportunities" => JoinFields(fields, "StageName", "Amount"),
            "leads" => JoinFields(fields, "Company", "Status"),
            "users" => JoinFields(fields, "Username", "Email"),
            _ => null
        };

        return new SalesforceRecordRow { Id = id, Name = name, Extra = extra, Fields = fields };
    }

    private static string? JoinFields(Dictionary<string, string?> fields, params string[] keys)
    {
        var parts = keys.Select(k => fields.TryGetValue(k, out var v) ? v : null).Where(v => !string.IsNullOrWhiteSpace(v));
        var s = string.Join(" · ", parts);
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    private static string? FlattenJson(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => el.GetString(),
        JsonValueKind.Number => el.ToString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Object when el.TryGetProperty("Name", out var n) => n.GetString(),
        JsonValueKind.Object => el.ToString(),
        _ => el.ToString()
    };

    private static string? GetJsonString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string NormalizeKey(string customerKey) =>
        string.IsNullOrWhiteSpace(customerKey) ? "unknown" : customerKey.Trim().ToLowerInvariant();

    private static string TrimErr(string body) =>
        body.Length <= 400 ? body : body[..400] + "…";

    public async Task<CrmUpsertResult?> TryUpsertLiveAsync(ConversationSession session, CancellationToken ct = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient(nameof(SalesforceCustomerLookup));
            string? token = null;
            string? instance = null;

            // Prefer per-customer admin-consent connection (bound tenant)
            var customerKey = session.Prospect.BoundCustomerKey
                              ?? session.Prospect.PlanviewCustomerKey
                              ?? session.Metadata.GetValueOrDefault("boundCustomerKey");
            if (!string.IsNullOrWhiteSpace(customerKey))
            {
                var conn = await _connections.FindAsync(TenantProvider.Salesforce, customerKey, ct);
                if (conn is { AuthMode: ConnectionAuthMode.AdminConsentOAuth })
                {
                    token = await _oauth.GetAccessTokenAsync(conn, ct);
                    instance = (conn.InstanceUrl ?? _options.SalesforceInstanceUrl).TrimEnd('/');
                }
            }

            // Fallback: global Connected App refresh token
            if (string.IsNullOrWhiteSpace(token) && _options.HasSalesforce)
            {
                await EnsureTokenAsync(ct);
                token = _accessToken;
                instance = InstanceUrl;
            }

            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(instance))
            {
                return null;
            }

            var plan = SalesUseCase.Detect(session);
            var last = session.Prospect.FullName?.Split(' ').LastOrDefault() ?? "Prospect";
            var first = session.Prospect.FullName?.Split(' ').FirstOrDefault();
            var company = session.Prospect.Company ?? "Unknown";
            var email = session.Prospect.Email;
            var description = session.HandoffSummary
                              ?? session.Prospect.SalesforceContextSummary
                              ?? "Sales Basic, the AG ONE agent";
            if (plan is not null)
            {
                description = $"{plan.Title}. {description}";
            }

            var liveBefore = session.Metadata.GetValueOrDefault("crm-source") == "salesforce-api";
            var leadId = liveBefore && LooksLikeSalesforceId(session.CrmLeadId, "00Q") ? session.CrmLeadId : null;
            if (string.IsNullOrWhiteSpace(leadId) && !string.IsNullOrWhiteSpace(email))
            {
                leadId = await QueryIdAsync(client, instance, token,
                    $"SELECT Id FROM Lead WHERE Email = '{Escape(email)}' AND IsConverted = false LIMIT 1", ct);
            }

            if (string.IsNullOrWhiteSpace(leadId))
            {
                var lead = new Dictionary<string, object?>
                {
                    ["LastName"] = last,
                    ["FirstName"] = first,
                    ["Company"] = company,
                    ["Email"] = email,
                    ["Phone"] = session.Prospect.Phone,
                    ["LeadSource"] = "SalesBasic AI SDR",
                    ["Description"] = description
                };
                if (string.IsNullOrWhiteSpace(session.Prospect.Phone))
                {
                    lead.Remove("Phone");
                }
                leadId = await CreateSObjectAsync(client, instance, token, "Lead", lead, ct);
            }

            if (string.IsNullOrWhiteSpace(leadId))
            {
                return null;
            }

            if (plan?.CreateAccount == true && string.IsNullOrWhiteSpace(session.Prospect.SalesforceAccountId))
            {
                session.Prospect.SalesforceAccountId = await QueryIdAsync(client, instance, token,
                    $"SELECT Id FROM Account WHERE Name = '{Escape(company)}' LIMIT 1", ct);
                if (string.IsNullOrWhiteSpace(session.Prospect.SalesforceAccountId))
                {
                    session.Prospect.SalesforceAccountId = await CreateSObjectAsync(client, instance, token, "Account",
                        new Dictionary<string, object?> { ["Name"] = company }, ct);
                }
            }

            string? contactId = session.Prospect.SalesforceContactId;
            if (string.IsNullOrWhiteSpace(contactId) && !string.IsNullOrWhiteSpace(email))
            {
                contactId = await QueryIdAsync(client, instance, token,
                    $"SELECT Id FROM Contact WHERE Email = '{Escape(email)}' LIMIT 1", ct);
            }

            var shouldContact = plan?.CreateContact == true
                                || !string.IsNullOrWhiteSpace(email)
                                || (session.Prospect.EmployeeCount is >= 500 && !string.IsNullOrWhiteSpace(company));
            if (string.IsNullOrWhiteSpace(contactId) && shouldContact)
            {
                var contact = new Dictionary<string, object?>
                {
                    ["LastName"] = last,
                    ["FirstName"] = first,
                    ["Email"] = email,
                    ["Phone"] = session.Prospect.Phone,
                    ["Description"] = "Created by Sales Basic, the AG ONE agent.\n" + description
                };
                if (string.IsNullOrWhiteSpace(session.Prospect.Phone))
                {
                    contact.Remove("Phone");
                }
                if (string.IsNullOrWhiteSpace(email))
                {
                    contact.Remove("Email");
                }
                if (!string.IsNullOrWhiteSpace(session.Prospect.SalesforceAccountId))
                {
                    contact["AccountId"] = session.Prospect.SalesforceAccountId;
                }

                contactId = await CreateSObjectAsync(client, instance, token, "Contact", contact, ct);
            }

            if (!string.IsNullOrWhiteSpace(contactId))
            {
                session.Prospect.SalesforceContactId = contactId;
            }

            var opportunityId = liveBefore && LooksLikeSalesforceId(session.CrmOpportunityId, "006") ? session.CrmOpportunityId : null;
            if (plan?.CreateOpportunity == true && string.IsNullOrWhiteSpace(opportunityId)
                && !string.IsNullOrWhiteSpace(session.Prospect.SalesforceAccountId))
            {
                opportunityId = await CreateSObjectAsync(client, instance, token, "Opportunity", new Dictionary<string, object?>
                {
                    ["Name"] = plan.OpportunityName,
                    ["AccountId"] = session.Prospect.SalesforceAccountId,
                    ["StageName"] = "Prospecting",
                    ["CloseDate"] = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd"),
                    ["Description"] = description
                }, ct);
            }

            var taskId = session.Metadata.GetValueOrDefault("sf-task");
            if (plan?.CreateTask == true && !(liveBefore && LooksLikeSalesforceId(taskId, "00T")))
            {
                var task = new Dictionary<string, object?>
                {
                    ["Subject"] = plan.TaskSubject,
                    ["Status"] = "Not Started",
                    ["Priority"] = "Normal",
                    ["Description"] = description
                };
                if (!string.IsNullOrWhiteSpace(contactId))
                {
                    task["WhoId"] = contactId;
                }
                else
                {
                    task["WhoId"] = leadId;
                }

                if (!string.IsNullOrWhiteSpace(opportunityId))
                {
                    task["WhatId"] = opportunityId;
                }
                else if (!string.IsNullOrWhiteSpace(session.Prospect.SalesforceAccountId))
                {
                    task["WhatId"] = session.Prospect.SalesforceAccountId;
                }

                taskId = await CreateSObjectAsync(client, instance, token, "Task", task, ct);
                if (!string.IsNullOrWhiteSpace(taskId))
                {
                    session.Metadata["sf-task"] = taskId;
                }
            }

            return new CrmUpsertResult
            {
                LeadId = leadId,
                AccountId = session.Prospect.SalesforceAccountId,
                ContactId = contactId,
                OpportunityId = opportunityId ?? session.CrmOpportunityId,
                TaskId = taskId,
                UseCase = plan?.Id,
                Status = "Synced",
                Source = "salesforce-api",
                PortalUrl = $"{instance}/lightning/r/Lead/{leadId}/view"
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Salesforce live upsert failed");
            return null;
        }
    }

    private SampleCustomer? FindSampleForKey(string key, string? customerName)
    {
        var lower = key.ToLowerInvariant();
        return _samples.FirstOrDefault(s =>
                   (!string.IsNullOrWhiteSpace(s.Domain) && s.Domain.Equals(lower, StringComparison.OrdinalIgnoreCase))
                   || (!string.IsNullOrWhiteSpace(customerName) && s.AccountName.Equals(customerName, StringComparison.OrdinalIgnoreCase))
                   || s.AccountName.Contains(lower.Split('.')[0], StringComparison.OrdinalIgnoreCase))
               ?? _samples.FirstOrDefault();
    }

    private SalesforceFetchResult BuildDemoFetch(string key, string resourceKey, int take, CustomerTenantConnection conn)
    {
        var sample = FindSampleForKey(key, conn.CustomerName);
        var rows = new List<SalesforceRecordRow>();
        switch (resourceKey)
        {
            case "accounts" or "account":
                rows.Add(new SalesforceRecordRow
                {
                    Id = sample?.AccountId ?? $"001DEMO{key.GetHashCode():X}",
                    Name = sample?.AccountName ?? conn.CustomerName ?? key,
                    Extra = $"{sample?.AccountType ?? "Customer"} · {sample?.Industry ?? "n/a"}"
                });
                break;
            case "contacts" or "contact":
                if (sample is not null)
                {
                    rows.Add(new SalesforceRecordRow
                    {
                        Id = sample.ContactId,
                        Name = sample.ContactName,
                        Extra = sample.ContactEmail
                    });
                }
                break;
            case "opportunities" or "opportunity" or "opps":
                foreach (var name in (sample?.RecentOpportunityNames ?? []).Take(take))
                {
                    rows.Add(new SalesforceRecordRow
                    {
                        Id = $"006DEMO{Math.Abs(name.GetHashCode()):X}",
                        Name = name,
                        Extra = $"Open · {sample?.OpenPipelineAmount:C0}"
                    });
                }
                break;
            case "leads" or "lead":
                rows.Add(new SalesforceRecordRow
                {
                    Id = $"00QDEMO{key.GetHashCode():X}",
                    Name = sample?.ContactName ?? "Demo Lead",
                    Extra = $"{sample?.AccountName ?? key} · SalesBasic demo"
                });
                break;
            default:
                rows.Add(new SalesforceRecordRow { Id = "demo", Name = "Demo record", Extra = resourceKey });
                break;
        }

        return new SalesforceFetchResult
        {
            Ok = true,
            CustomerKey = key,
            Resource = resourceKey,
            Source = "demo",
            InstanceUrl = conn.InstanceUrl ?? $"https://{key}.my.salesforce.com",
            TotalSize = rows.Count,
            Records = rows,
            Summary = $"Demo Salesforce {resourceKey} for `{key}`: {rows.Count} sample row(s) (AllowDemoIntegrations)."
        };
    }

    private async Task<string?> QueryIdAsync(
        HttpClient client,
        string instance,
        string token,
        string soql,
        CancellationToken ct)
    {
        var url = $"{instance}/services/data/v59.0/query?q={Uri.EscapeDataString(soql)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            return null;
        }

        using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!doc.RootElement.TryGetProperty("records", out var records) || records.GetArrayLength() == 0)
        {
            return null;
        }

        return records[0].TryGetProperty("Id", out var id) ? id.GetString() : null;
    }

    private static bool LooksLikeSalesforceId(string? value, string prefix) =>
        !string.IsNullOrWhiteSpace(value)
        && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && value.Length is 15 or 18;

    private async Task<string?> CreateSObjectAsync(
        HttpClient client,
        string instance,
        string token,
        string sobject,
        Dictionary<string, object?> fields,
        CancellationToken ct)
    {
        using var create = new HttpRequestMessage(HttpMethod.Post, $"{instance}/services/data/v59.0/sobjects/{sobject}")
        {
            Content = new StringContent(JsonSerializer.Serialize(fields), Encoding.UTF8, "application/json")
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await client.SendAsync(create, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("Salesforce {SObject} create failed: {Status} {Body}", sobject, res.StatusCode, body);
            return null;
        }

        var created = await JsonSerializer.DeserializeAsync<CreateResponse>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct);
        return created?.Id;
    }

    private static SalesforceCustomerContext ToContext(SampleCustomer hit, string source)
    {
        var ctx = new SalesforceCustomerContext
        {
            Found = true,
            AccountId = hit.AccountId,
            AccountName = hit.AccountName,
            AccountType = hit.AccountType,
            Industry = hit.Industry,
            OwnerName = hit.OwnerName,
            ContactId = hit.ContactId,
            ContactName = hit.ContactName,
            ContactEmail = hit.ContactEmail,
            OpenOpportunityCount = hit.OpenOpportunityCount,
            OpenPipelineAmount = hit.OpenPipelineAmount,
            RecentOpportunityNames = hit.RecentOpportunityNames,
            ClosedLostNames = hit.ClosedLostNames,
            IsExistingCustomer = hit.IsExistingCustomer,
            Source = source
        };
        ctx.Summary = BuildSummary(ctx);
        return ctx;
    }

    private static string BuildSummary(SalesforceCustomerContext ctx) =>
        $"{ctx.AccountName} ({ctx.AccountType ?? "Account"}) · Owner {ctx.OwnerName ?? "n/a"} · " +
        $"Open opps {ctx.OpenOpportunityCount} / {ctx.OpenPipelineAmount:C0} · " +
        (ctx.IsExistingCustomer ? "Existing customer" : "Prospect") +
        (ctx.RecentOpportunityNames.Count == 0 ? "" : $" · Recent: {string.Join(", ", ctx.RecentOpportunityNames.Take(3))}");

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("'", "\\'");

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private sealed class SampleCustomer
    {
        public string AccountId { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;
        public string AccountType { get; set; } = "Customer";
        public string Industry { get; set; } = string.Empty;
        public string Domain { get; set; } = string.Empty;
        public string OwnerName { get; set; } = string.Empty;
        public string ContactId { get; set; } = string.Empty;
        public string ContactName { get; set; } = string.Empty;
        public string ContactEmail { get; set; } = string.Empty;
        public int OpenOpportunityCount { get; set; }
        public decimal OpenPipelineAmount { get; set; }
        public List<string> RecentOpportunityNames { get; set; } = [];
        public List<string> ClosedLostNames { get; set; } = [];
        public bool IsExistingCustomer { get; set; } = true;
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = string.Empty;
        [JsonPropertyName("instance_url")] public string InstanceUrl { get; set; } = string.Empty;
    }

    private sealed class QueryResponse<T>
    {
        public List<T> Records { get; set; } = [];
    }

    private sealed class SfContact
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Email { get; set; }
        public string? AccountId { get; set; }
        public SfAccount? Account { get; set; }
    }

    private sealed class SfAccount
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? Industry { get; set; }
        public SfOwner? Owner { get; set; }
    }

    private sealed class SfOwner
    {
        public string? Name { get; set; }
    }

    private sealed class SfOpportunity
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public decimal? Amount { get; set; }
        public bool? IsClosed { get; set; }
        public bool? IsWon { get; set; }
        public string? StageName { get; set; }
    }

    private sealed class CreateResponse
    {
        public string? Id { get; set; }
        public bool Success { get; set; }
    }
}

public sealed class HybridSalesforceConnector(
    FileSalesforceConnector fileConnector,
    SalesforceCustomerLookup lookup,
    ILogger<HybridSalesforceConnector> logger) : ICrmConnector
{
    public async Task<CrmUpsertResult> UpsertProspectAsync(ConversationSession session, CancellationToken ct = default)
    {
        var live = await lookup.TryUpsertLiveAsync(session, ct);
        var local = await fileConnector.UpsertProspectAsync(session, ct);
        if (live is null)
        {
            return local;
        }

        logger.LogInformation("Salesforce live sync lead={LeadId} contact={ContactId} source={Source}",
            live.LeadId, live.ContactId, live.Source);
        return new CrmUpsertResult
        {
            LeadId = live.LeadId,
            AccountId = live.AccountId ?? local.AccountId,
            ContactId = live.ContactId ?? local.ContactId,
            OpportunityId = live.OpportunityId ?? local.OpportunityId,
            TaskId = live.TaskId ?? local.TaskId,
            UseCase = live.UseCase ?? local.UseCase,
            Status = "Synced",
            Source = live.Source,
            PortalUrl = live.PortalUrl
        };
    }
}
