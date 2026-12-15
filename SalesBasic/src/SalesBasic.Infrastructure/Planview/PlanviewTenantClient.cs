using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Connections;
using SalesBasic.Infrastructure.Knowledge;

namespace SalesBasic.Infrastructure.Planview;

public sealed class PlanviewTenantClient : IPlanviewTenantClient
{
    private readonly SalesBasicOptions _options;
    private readonly ICustomerConnectionStore _connections;
    private readonly TenantOAuthService _oauth;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<PlanviewTenantClient> _logger;
    private readonly IReadOnlyList<SampleTenant> _samples;

    public PlanviewTenantClient(
        IOptions<SalesBasicOptions> options,
        ICustomerConnectionStore connections,
        TenantOAuthService oauth,
        IHttpClientFactory httpClientFactory,
        ILogger<PlanviewTenantClient> logger)
    {
        _options = options.Value;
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
            var sample = FindSample(customerKey);
            if (sample is null)
            {
                return new PlanviewHealthReport
                {
                    Healthy = false,
                    CustomerKey = customerKey,
                    Status = "NotConnected",
                    Source = "none",
                    Checks = ["No Planview admin-consent connection for this customer."],
                    LatencyMs = (int)sw.ElapsedMilliseconds
                };
            }

            return new PlanviewHealthReport
            {
                Healthy = sample.Healthy,
                CustomerKey = sample.CustomerKey,
                TenantName = sample.TenantName,
                Environment = sample.Environment,
                Status = sample.Healthy ? "Healthy" : "Degraded",
                Source = "demo",
                Checks =
                [
                    "Demo admin-consent connection (or sample index)",
                    "Auth token present",
                    "Entitlements endpoint reachable (simulated)",
                    "Usage endpoint reachable (simulated)"
                ],
                LatencyMs = (int)sw.ElapsedMilliseconds
            };
        }

        if (connection.AuthMode == ConnectionAuthMode.Demo || !_options.HasPlanviewOAuthApp)
        {
            var sample = FindSampleOrDefault(customerKey) ?? FindSampleOrDefault(connection.CustomerKey);
            return new PlanviewHealthReport
            {
                Healthy = sample?.Healthy ?? true,
                CustomerKey = connection.CustomerKey,
                TenantName = string.IsNullOrWhiteSpace(connection.CustomerName)
                    ? sample?.TenantName ?? connection.CustomerKey
                    : connection.CustomerName,
                Environment = sample?.Environment ?? "production",
                Status = (sample?.Healthy ?? true) ? "Healthy" : "Degraded",
                Source = "demo",
                Checks =
                [
                    $"Admin consent granted ({connection.AuthMode})",
                    "Per-customer token stored (no username/password)",
                    sample is null
                        ? "Sample entitlements not found — connect live Planview OAuth for real SKUs"
                        : $"Sample entitlements loaded ({sample.Purchased.Count} SKUs)"
                ],
                LatencyMs = (int)sw.ElapsedMilliseconds
            };
        }

        try
        {
            var token = await _oauth.GetAccessTokenAsync(connection, ct);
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
                var live = await FetchLivePurchasedAsync(connection, ct);
                if (live.Count > 0)
                {
                    return live;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Planview purchased API failed; using sample/demo");
            }
        }

        var sample = ResolveSample(customerKey, connection);
        return sample?.Purchased.Select(MapEntitlement).ToList() ?? [];
    }

    public async Task<IReadOnlyList<PlanviewUsageMetric>> GetUsageAsync(string customerKey, CancellationToken ct = default)
    {
        var connection = await _connections.FindAsync(TenantProvider.Planview, customerKey, ct);
        if (connection is { AuthMode: ConnectionAuthMode.AdminConsentOAuth } && _options.HasPlanviewOAuthApp)
        {
            try
            {
                var live = await FetchLiveUsageAsync(connection, ct);
                if (live.Count > 0)
                {
                    return live;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Planview usage API failed; using sample/demo");
            }
        }

        var sample = ResolveSample(customerKey, connection);
        return sample?.Usage.Select(MapUsage).ToList() ?? [];
    }

    public async Task<PlanviewTenantSnapshot> GetSnapshotAsync(string customerKey, CancellationToken ct = default)
    {
        var health = await HealthCheckAsync(customerKey, ct);
        var purchased = await GetPurchasedAsync(customerKey, ct);
        var usage = await GetUsageAsync(customerKey, ct);
        var found = health.Source != "none" || purchased.Count > 0;
        var summary = found
            ? $"{(string.IsNullOrWhiteSpace(health.TenantName) ? customerKey : health.TenantName)}: {(health.Healthy ? "healthy" : health.Status)}; " +
              $"bought {purchased.Count} SKUs; " +
              string.Join(", ", purchased.Take(3).Select(p => $"{p.ProductName} {p.QuantityAssigned}/{p.QuantityPurchased}")) +
              (usage.Count == 0 ? "" : $"; usage: {string.Join(", ", usage.Take(3).Select(u => $"{u.Metric}={u.Value}{u.Unit}"))}")
            : "No Planview tenant connected for this customer.";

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

    private SampleTenant? ResolveSample(string customerKey, CustomerTenantConnection? connection)
    {
        var matched = FindSample(customerKey)
            ?? (connection is null ? null : FindSample(connection.CustomerKey));
        if (matched is not null)
        {
            return matched;
        }

        // Demo / no-live: any connected customer gets the first sample tenant so the UI and agent have SKUs.
        if (connection is { AuthMode: ConnectionAuthMode.Demo } || !_options.HasPlanviewOAuthApp)
        {
            return _samples.FirstOrDefault();
        }

        return null;
    }

    private SampleTenant? FindSampleOrDefault(string customerKey) =>
        FindSample(customerKey) ?? _samples.FirstOrDefault();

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
