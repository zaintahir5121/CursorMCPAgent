using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Connections;
using SalesBasic.Infrastructure.Knowledge;

namespace SalesBasic.Infrastructure.Planview;

public sealed class PlanviewTenantClient : IPlanviewTenantClient
{
    private readonly IIntegrationSettings _settings;
    private readonly ICustomerConnectionStore _connections;
    private readonly TenantOAuthService _oauth;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<PlanviewTenantClient> _logger;
    private readonly IReadOnlyList<SampleTenant> _samples;

    private SalesBasicOptions _options => _settings.Current;

    public PlanviewTenantClient(
        IIntegrationSettings settings,
        ICustomerConnectionStore connections,
        TenantOAuthService oauth,
        IHttpClientFactory httpClientFactory,
        ILogger<PlanviewTenantClient> logger)
    {
        _settings = settings;
        _connections = connections;
        _oauth = oauth;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        var root = FileKnowledgeSearch.ResolveDataRoot(_options.DataPath);
        var path = Path.Combine(root, "samples", "planview-tenants.json");
        _samples = File.Exists(path)
            ? JsonSerializer.Deserialize<List<SampleTenant>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? []
            : [];
    }

    public async Task<PlanviewHealthReport> HealthCheckAsync(string customerKey, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var connection = await _connections.FindAsync(TenantProvider.Planview, customerKey, ct);
        if (connection is null)
        {
            if (_options.AllowDemoIntegrations)
            {
                var sample = FindSample(customerKey);
                if (sample is not null)
                {
                    return DemoHealth(sample, sw);
                }
            }

            return NotConnected(customerKey, sw);
        }

        if (connection.AuthMode == ConnectionAuthMode.Demo)
        {
            if (!_options.AllowDemoIntegrations)
            {
                return new PlanviewHealthReport
                {
                    Healthy = false,
                    CustomerKey = connection.CustomerKey,
                    TenantName = connection.CustomerName,
                    Status = "NotConnected",
                    Source = "none",
                    Checks =
                    [
                        "This connection used demo tokens, which are disabled.",
                        "Reconnect Planview with real admin-consent OAuth after saving Client ID/Secret in Settings."
                    ],
                    LatencyMs = (int)sw.ElapsedMilliseconds
                };
            }

            var sample = FindSample(customerKey) ?? FindSample(connection.CustomerKey) ?? _samples.FirstOrDefault();
            return sample is null
                ? NotConnected(customerKey, sw)
                : DemoHealth(sample, sw, connection.CustomerKey, connection.CustomerName);
        }

        if (!_options.HasPlanviewOAuthApp)
        {
            return new PlanviewHealthReport
            {
                Healthy = false,
                CustomerKey = connection.CustomerKey,
                Status = "NotConfigured",
                Source = "none",
                Checks =
                [
                    "Planview OAuth app credentials are missing.",
                    "Save Client ID/Secret + API URLs in Settings, then reconnect."
                ],
                LatencyMs = (int)sw.ElapsedMilliseconds
            };
        }

        try
        {
            var token = await _oauth.GetAccessTokenAsync(connection, ct);
            if (string.IsNullOrWhiteSpace(token) || token.StartsWith("demo-", StringComparison.OrdinalIgnoreCase))
            {
                return new PlanviewHealthReport
                {
                    Healthy = false,
                    CustomerKey = connection.CustomerKey,
                    Status = "NotConnected",
                    Source = "none",
                    Checks = ["No valid live Planview access token. Reconnect with real admin consent."],
                    LatencyMs = (int)sw.ElapsedMilliseconds
                };
            }

            var client = _httpClientFactory.CreateClient(nameof(PlanviewTenantClient));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var baseUrl = (connection.InstanceUrl ?? _options.PlanviewApiBaseUrl).TrimEnd('/');
            using var res = await client.GetAsync($"{baseUrl}/v1/health", ct);
            var ok = res.IsSuccessStatusCode;
            return new PlanviewHealthReport
            {
                Healthy = ok,
                CustomerKey = connection.CustomerKey,
                TenantName = connection.CustomerName,
                Status = ok ? "Healthy" : $"HTTP {(int)res.StatusCode}",
                Source = "planview-api",
                ApiVersion = "v1",
                Checks = ok
                    ? ["OAuth token valid", "GET /v1/health succeeded"]
                    : ["OAuth token present", $"GET /v1/health returned {(int)res.StatusCode}"],
                LatencyMs = (int)sw.ElapsedMilliseconds
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Planview live health check failed for {Customer}", customerKey);
            return new PlanviewHealthReport
            {
                Healthy = false,
                CustomerKey = customerKey,
                Status = "Error",
                Source = "planview-api",
                Checks = [ex.Message],
                LatencyMs = (int)sw.ElapsedMilliseconds
            };
        }
    }

    public async Task<IReadOnlyList<PlanviewEntitlement>> GetPurchasedAsync(string customerKey, CancellationToken ct = default)
    {
        var connection = await _connections.FindAsync(TenantProvider.Planview, customerKey, ct);
        if (connection is { AuthMode: ConnectionAuthMode.AdminConsentOAuth } && _options.HasPlanviewOAuthApp)
        {
            try
            {
                return await FetchLivePurchasedAsync(connection, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Planview purchased API failed");
                return [];
            }
        }

        if (_options.AllowDemoIntegrations)
        {
            var sample = FindSample(customerKey) ?? (connection is null ? null : FindSample(connection.CustomerKey));
            return sample?.Purchased.Select(MapEntitlement).ToList() ?? [];
        }

        return [];
    }

    public async Task<IReadOnlyList<PlanviewUsageMetric>> GetUsageAsync(string customerKey, CancellationToken ct = default)
    {
        var connection = await _connections.FindAsync(TenantProvider.Planview, customerKey, ct);
        if (connection is { AuthMode: ConnectionAuthMode.AdminConsentOAuth } && _options.HasPlanviewOAuthApp)
        {
            try
            {
                return await FetchLiveUsageAsync(connection, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Planview usage API failed");
                return [];
            }
        }

        if (_options.AllowDemoIntegrations)
        {
            var sample = FindSample(customerKey) ?? (connection is null ? null : FindSample(connection.CustomerKey));
            return sample?.Usage.Select(MapUsage).ToList() ?? [];
        }

        return [];
    }

    public async Task<PlanviewTenantSnapshot> GetSnapshotAsync(string customerKey, CancellationToken ct = default)
    {
        var health = await HealthCheckAsync(customerKey, ct);
        var purchased = await GetPurchasedAsync(customerKey, ct);
        var usage = await GetUsageAsync(customerKey, ct);
        var found = health.Source is "planview-api" or "demo" || purchased.Count > 0;
        var summary = found
            ? $"{(string.IsNullOrWhiteSpace(health.TenantName) ? customerKey : health.TenantName)}: {(health.Healthy ? "healthy" : health.Status)}; " +
              $"bought {purchased.Count} SKUs; " +
              string.Join(", ", purchased.Take(3).Select(p => $"{p.ProductName} {p.QuantityAssigned}/{p.QuantityPurchased}")) +
              (usage.Count == 0 ? "" : $"; usage: {string.Join(", ", usage.Take(3).Select(u => $"{u.Metric}={u.Value}{u.Unit}"))}")
            : "Planview is **not connected** for this customer. No dummy entitlements are used.";

        return new PlanviewTenantSnapshot
        {
            Found = found,
            CustomerKey = customerKey,
            TenantName = health.TenantName,
            Health = health,
            Purchased = purchased,
            Usage = usage,
            Summary = summary,
            Source = health.Source
        };
    }

    private async Task<IReadOnlyList<PlanviewEntitlement>> FetchLivePurchasedAsync(CustomerTenantConnection connection, CancellationToken ct)
    {
        var token = await _oauth.GetAccessTokenAsync(connection, ct);
        if (string.IsNullOrWhiteSpace(token) || token.StartsWith("demo-", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var client = _httpClientFactory.CreateClient(nameof(PlanviewTenantClient));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var baseUrl = (connection.InstanceUrl ?? _options.PlanviewApiBaseUrl).TrimEnd('/');
        using var res = await client.GetAsync($"{baseUrl}/v1/entitlements", ct);
        if (!res.IsSuccessStatusCode)
        {
            return [];
        }

        var payload = await JsonSerializer.DeserializeAsync<List<PlanviewEntitlement>>(await res.Content.ReadAsStreamAsync(ct),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, ct);
        return payload ?? [];
    }

    private async Task<IReadOnlyList<PlanviewUsageMetric>> FetchLiveUsageAsync(CustomerTenantConnection connection, CancellationToken ct)
    {
        var token = await _oauth.GetAccessTokenAsync(connection, ct);
        if (string.IsNullOrWhiteSpace(token) || token.StartsWith("demo-", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var client = _httpClientFactory.CreateClient(nameof(PlanviewTenantClient));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var baseUrl = (connection.InstanceUrl ?? _options.PlanviewApiBaseUrl).TrimEnd('/');
        using var res = await client.GetAsync($"{baseUrl}/v1/usage?period=last-30-days", ct);
        if (!res.IsSuccessStatusCode)
        {
            return [];
        }

        var payload = await JsonSerializer.DeserializeAsync<List<PlanviewUsageMetric>>(await res.Content.ReadAsStreamAsync(ct),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, ct);
        return payload ?? [];
    }

    private static PlanviewHealthReport NotConnected(string customerKey, Stopwatch sw) => new()
    {
        Healthy = false,
        CustomerKey = customerKey,
        Status = "NotConnected",
        Source = "none",
        Checks =
        [
            "Planview is not connected for this customer.",
            "Configure OAuth in Settings, then Connect Planview with admin consent (no demo tokens)."
        ],
        LatencyMs = (int)sw.ElapsedMilliseconds
    };

    private static PlanviewHealthReport DemoHealth(SampleTenant sample, Stopwatch sw, string? key = null, string? name = null) => new()
    {
        Healthy = sample.Healthy,
        CustomerKey = key ?? sample.CustomerKey,
        TenantName = name ?? sample.TenantName,
        Environment = sample.Environment,
        Status = sample.Healthy ? "Healthy" : "Degraded",
        Source = "demo",
        Checks =
        [
            "Demo mode (AllowDemoIntegrations=true)",
            $"Sample entitlements loaded ({sample.Purchased.Count} SKUs)"
        ],
        LatencyMs = (int)sw.ElapsedMilliseconds
    };

    private SampleTenant? FindSample(string customerKey)
    {
        if (string.IsNullOrWhiteSpace(customerKey) || _samples.Count == 0)
        {
            return null;
        }

        var key = customerKey.Trim().ToLowerInvariant();
        return _samples.FirstOrDefault(s =>
            s.CustomerKey.Equals(key, StringComparison.OrdinalIgnoreCase)
            || key.Contains(s.CustomerKey, StringComparison.OrdinalIgnoreCase)
            || s.CustomerKey.Contains(key, StringComparison.OrdinalIgnoreCase)
            || s.TenantName.Contains(key, StringComparison.OrdinalIgnoreCase));
    }

    private static PlanviewEntitlement MapEntitlement(SampleEntitlement e) => new()
    {
        Sku = e.Sku,
        ProductName = e.ProductName,
        QuantityPurchased = e.QuantityPurchased,
        QuantityAssigned = e.QuantityAssigned,
        Term = e.Term,
        RenewalDate = e.RenewalDate
    };

    private static PlanviewUsageMetric MapUsage(SampleUsage u) => new()
    {
        Metric = u.Metric,
        ProductName = u.ProductName,
        Value = u.Value,
        Unit = u.Unit,
        Period = u.Period
    };

    private sealed class SampleTenant
    {
        public string CustomerKey { get; set; } = string.Empty;
        public string TenantName { get; set; } = string.Empty;
        public string Environment { get; set; } = "production";
        public bool Healthy { get; set; } = true;
        public List<SampleEntitlement> Purchased { get; set; } = [];
        public List<SampleUsage> Usage { get; set; } = [];
    }

    private sealed class SampleEntitlement
    {
        public string Sku { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int QuantityPurchased { get; set; }
        public int QuantityAssigned { get; set; }
        public string Term { get; set; } = "Annual";
        public DateTimeOffset? RenewalDate { get; set; }
    }

    private sealed class SampleUsage
    {
        public string Metric { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public double Value { get; set; }
        public string Unit { get; set; } = "count";
        public string Period { get; set; } = "last-30-days";
    }
}
