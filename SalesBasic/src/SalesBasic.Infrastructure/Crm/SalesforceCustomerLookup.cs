using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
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

    public async Task<CrmUpsertResult?> TryUpsertLiveAsync(ConversationSession session, CancellationToken ct = default)
    {
        if (!_options.HasSalesforce)
        {
            return null;
        }

        try
        {
            await EnsureTokenAsync(ct);
            var client = _httpClientFactory.CreateClient(nameof(SalesforceCustomerLookup));
            var lead = new Dictionary<string, object?>
            {
                ["LastName"] = session.Prospect.FullName?.Split(' ').LastOrDefault() ?? "Prospect",
                ["FirstName"] = session.Prospect.FullName?.Split(' ').FirstOrDefault(),
                ["Company"] = session.Prospect.Company ?? "Unknown",
                ["Email"] = session.Prospect.Email,
                ["LeadSource"] = "SalesBasic AI SDR",
                ["Description"] = session.HandoffSummary ?? session.Prospect.SalesforceContextSummary
            };
            if (!string.IsNullOrWhiteSpace(session.Prospect.SalesforceAccountId))
            {
                // Keep description linkage when account already known
                lead["Description"] = (lead["Description"] ?? "") + $"\nAccountId={session.Prospect.SalesforceAccountId}";
            }

            using var create = new HttpRequestMessage(HttpMethod.Post, $"{InstanceUrl}/services/data/v59.0/sobjects/Lead")
            {
                Content = new StringContent(JsonSerializer.Serialize(lead), Encoding.UTF8, "application/json")
            };
            create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            using var res = await client.SendAsync(create, ct);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("Salesforce Lead create failed: {Status} {Body}", res.StatusCode, body);
                return null;
            }

            var created = await JsonSerializer.DeserializeAsync<CreateResponse>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct);
            var leadId = created?.Id ?? session.CrmLeadId ?? "unknown";
            return new CrmUpsertResult
            {
                LeadId = leadId,
                ContactId = session.Prospect.SalesforceContactId,
                OpportunityId = session.CrmOpportunityId,
                Status = "Synced",
                PortalUrl = $"{InstanceUrl}/lightning/r/Lead/{leadId}/view"
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Salesforce live upsert failed");
            return null;
        }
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

        logger.LogInformation("Salesforce live sync lead={LeadId}", live.LeadId);
        return new CrmUpsertResult
        {
            LeadId = live.LeadId,
            ContactId = live.ContactId ?? local.ContactId,
            OpportunityId = live.OpportunityId ?? local.OpportunityId,
            Status = "Synced",
            PortalUrl = live.PortalUrl
        };
    }
}
