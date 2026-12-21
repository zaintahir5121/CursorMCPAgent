using System.Text.Json.Serialization;

namespace SalesBasic.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TenantProvider
{
    Salesforce,
    Planview,
    Entra
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConnectionAuthMode
{
    AdminConsentOAuth,
    Demo
}

public sealed class CustomerTenantConnection
{
    public string ConnectionId { get; set; } = Guid.NewGuid().ToString("N");
    public TenantProvider Provider { get; set; }
    public ConnectionAuthMode AuthMode { get; set; } = ConnectionAuthMode.AdminConsentOAuth;
    /// <summary>Stable customer key (domain or account slug) — supports many customers.</summary>
    public string CustomerKey { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? TenantId { get; set; }
    public string? InstanceUrl { get; set; }
    public string? LoginHint { get; set; }
    public string? ConnectedByEmail { get; set; }
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public DateTimeOffset? AccessTokenExpiresAt { get; set; }
    public IReadOnlyList<string> Scopes { get; set; } = [];
    public bool AdminConsentGranted { get; set; }
    public DateTimeOffset ConnectedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string Status { get; set; } = "Connected";
}

public sealed class OAuthStartRequest
{
    public string CustomerKey { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? LoginHint { get; set; }
    public string? ReturnUrl { get; set; }
}

public sealed class OAuthStartResponse
{
    public string AuthorizeUrl { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool Configured { get; set; } = true;
    public bool RequiresSettings { get; set; }
    public string? SettingsUrl { get; set; }
    public string? GuideUrl { get; set; }
}

/// <summary>UI/App Secrets overlay for production Salesforce + Planview OAuth (no passwords).</summary>
public sealed class IntegrationSettingsDto
{
    public string? PublicBaseUrl { get; set; }
    public bool? AllowDemoIntegrations { get; set; }

    public string? SalesforceClientId { get; set; }
    public string? SalesforceClientSecret { get; set; }
    public string? SalesforceLoginUrl { get; set; }
    public string? SalesforceInstanceUrl { get; set; }
    public string? SalesforceOAuthScopes { get; set; }

    public string? PlanviewClientId { get; set; }
    public string? PlanviewClientSecret { get; set; }
    public string? PlanviewAuthUrl { get; set; }
    public string? PlanviewTokenUrl { get; set; }
    public string? PlanviewApiBaseUrl { get; set; }
    public string? PlanviewOAuthScopes { get; set; }
}

public sealed class IntegrationSettingsPublicView
{
    public string PublicBaseUrl { get; set; } = string.Empty;
    public bool AllowDemoIntegrations { get; set; }
    public bool SalesforceConfigured { get; set; }
    public bool PlanviewConfigured { get; set; }
    public string SalesforceLoginUrl { get; set; } = string.Empty;
    public string SalesforceInstanceUrl { get; set; } = string.Empty;
    public string SalesforceCallbackUrl { get; set; } = string.Empty;
    public string PlanviewAuthUrl { get; set; } = string.Empty;
    public string PlanviewTokenUrl { get; set; } = string.Empty;
    public string PlanviewApiBaseUrl { get; set; } = string.Empty;
    public string PlanviewCallbackUrl { get; set; } = string.Empty;
    public bool SalesforceClientIdSet { get; set; }
    public bool SalesforceClientSecretSet { get; set; }
    public bool PlanviewClientIdSet { get; set; }
    public bool PlanviewClientSecretSet { get; set; }
    public string[] CapabilitiesWhenConnected { get; set; } = [];
}

public sealed class DemoConnectRequest
{
    public TenantProvider Provider { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? LoginHint { get; set; }
}

public sealed class PlanviewHealthReport
{
    public bool Healthy { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public string Environment { get; set; } = "production";
    public string ApiVersion { get; set; } = "1.0";
    public int LatencyMs { get; set; }
    public string Status { get; set; } = "Unknown";
    public string Source { get; set; } = "none"; // none | demo | planview-api
    public DateTimeOffset CheckedAt { get; set; } = DateTimeOffset.UtcNow;
    public IReadOnlyList<string> Checks { get; set; } = [];
}

public sealed class PlanviewEntitlement
{
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int QuantityPurchased { get; set; }
    public int QuantityAssigned { get; set; }
    public string Term { get; set; } = "Annual";
    public DateTimeOffset? RenewalDate { get; set; }
}

public sealed class PlanviewUsageMetric
{
    public string Metric { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public double Value { get; set; }
    public string Unit { get; set; } = "count";
    public string Period { get; set; } = "last-30-days";
}

public sealed class PlanviewTenantSnapshot
{
    public bool Found { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public PlanviewHealthReport Health { get; set; } = new();
    public IReadOnlyList<PlanviewEntitlement> Purchased { get; set; } = [];
    public IReadOnlyList<PlanviewUsageMetric> Usage { get; set; } = [];
    public string Summary { get; set; } = string.Empty;
    public string Source { get; set; } = "none";
}

public sealed class ConnectionPublicView
{
    public string ConnectionId { get; set; } = string.Empty;
    public TenantProvider Provider { get; set; }
    public ConnectionAuthMode AuthMode { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? TenantId { get; set; }
    public string? InstanceUrl { get; set; }
    public string? LoginHint { get; set; }
    public string? ConnectedByEmail { get; set; }
    public bool AdminConsentGranted { get; set; }
    public DateTimeOffset ConnectedAt { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool HasRefreshToken { get; set; }
}

/// <summary>Live Salesforce REST probe using the per-customer admin-consent token.</summary>
public sealed class SalesforceHealthReport
{
    public bool Healthy { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? InstanceUrl { get; set; }
    public string? OrganizationId { get; set; }
    public string? OrganizationName { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string ApiVersion { get; set; } = "v59.0";
    public int LatencyMs { get; set; }
    public string Status { get; set; } = "Unknown";
    public string Source { get; set; } = "none"; // none | salesforce-api
    public DateTimeOffset CheckedAt { get; set; } = DateTimeOffset.UtcNow;
    public IReadOnlyList<string> Checks { get; set; } = [];
    public string? Error { get; set; }
    public Dictionary<string, int> RecordCounts { get; set; } = new();
}

public sealed class SalesforceRecordRow
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Extra { get; set; }
    public Dictionary<string, string?> Fields { get; set; } = new();
}

public sealed class SalesforceFetchResult
{
    public bool Ok { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public string Resource { get; set; } = string.Empty;
    public string Source { get; set; } = "none";
    public string? InstanceUrl { get; set; }
    public string? Soql { get; set; }
    public int TotalSize { get; set; }
    public IReadOnlyList<SalesforceRecordRow> Records { get; set; } = [];
    public string Summary { get; set; } = string.Empty;
    public string? Error { get; set; }
}

public sealed class SalesforceTenantSnapshot
{
    public bool Found { get; set; }
    public string CustomerKey { get; set; } = string.Empty;
    public SalesforceHealthReport Health { get; set; } = new();
    public IReadOnlyList<SalesforceRecordRow> Accounts { get; set; } = [];
    public IReadOnlyList<SalesforceRecordRow> Contacts { get; set; } = [];
    public IReadOnlyList<SalesforceRecordRow> Opportunities { get; set; } = [];
    public IReadOnlyList<SalesforceRecordRow> Leads { get; set; } = [];
    public string Summary { get; set; } = string.Empty;
    public string Source { get; set; } = "none";
}
