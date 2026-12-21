using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Connections;

public sealed class IntegrationSettingsService : IIntegrationSettings
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IOptions<SalesBasicOptions> _seed;
    private readonly ILogger<IntegrationSettingsService> _logger;
    private readonly object _gate = new();
    private IntegrationSettingsDto _overlay = new();
    private SalesBasicOptions _current;

    public IntegrationSettingsService(IOptions<SalesBasicOptions> seed, ILogger<IntegrationSettingsService> logger)
    {
        _seed = seed;
        _logger = logger;
        _current = Clone(seed.Value);
        LoadFromDisk();
        Rebuild();
    }

    public SalesBasicOptions Current
    {
        get
        {
            lock (_gate) return _current;
        }
    }

    public IntegrationSettingsPublicView GetPublicView()
    {
        var o = Current;
        var baseUrl = o.PublicBaseUrl.TrimEnd('/');
        return new IntegrationSettingsPublicView
        {
            PublicBaseUrl = o.PublicBaseUrl,
            AllowDemoIntegrations = o.AllowDemoIntegrations,
            SalesforceConfigured = o.HasSalesforceOAuthApp,
            PlanviewConfigured = o.HasPlanviewOAuthApp,
            SalesforceLoginUrl = o.SalesforceLoginUrl,
            SalesforceInstanceUrl = o.SalesforceInstanceUrl,
            SalesforceCallbackUrl = $"{baseUrl}/api/connections/salesforce/callback",
            PlanviewAuthUrl = o.PlanviewAuthUrl,
            PlanviewTokenUrl = o.PlanviewTokenUrl,
            PlanviewApiBaseUrl = o.PlanviewApiBaseUrl,
            PlanviewCallbackUrl = $"{baseUrl}/api/connections/planview/callback",
            SalesforceClientIdSet = !string.IsNullOrWhiteSpace(o.SalesforceClientId),
            SalesforceClientSecretSet = !string.IsNullOrWhiteSpace(o.SalesforceClientSecret),
            PlanviewClientIdSet = !string.IsNullOrWhiteSpace(o.PlanviewClientId),
            PlanviewClientSecretSet = !string.IsNullOrWhiteSpace(o.PlanviewClientSecret),
            CapabilitiesWhenConnected =
            [
                "Look up Accounts, Contacts, Opportunities in the customer Salesforce org",
                "Create/update Leads on meeting handoff",
                "Run Planview tenant health checks",
                "Read purchased entitlements / SKUs and seat assignment",
                "Read usage metrics (last 30 days)",
                "Answer chat questions using that customer’s live org data (no dummy data)"
            ]
        };
    }

    public Task SaveAsync(IntegrationSettingsDto patch, CancellationToken ct = default)
    {
        lock (_gate)
        {
            MergeOverlay(_overlay, patch);
            var path = ResolvePath(_seed.Value.IntegrationSettingsPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Never write blank secrets over existing unless explicitly provided as empty string with clear intent —
            // blank fields in the UI mean "leave unchanged".
            File.WriteAllText(path, JsonSerializer.Serialize(_overlay, JsonOpts));
            Rebuild();
            _logger.LogInformation(
                "Integration settings saved. SalesforceConfigured={Sf} PlanviewConfigured={Pv} Demo={Demo}",
                _current.HasSalesforceOAuthApp, _current.HasPlanviewOAuthApp, _current.AllowDemoIntegrations);
        }

        return Task.CompletedTask;
    }

    private void LoadFromDisk()
    {
        try
        {
            var path = ResolvePath(_seed.Value.IntegrationSettingsPath);
            if (!File.Exists(path))
            {
                return;
            }

            var dto = JsonSerializer.Deserialize<IntegrationSettingsDto>(File.ReadAllText(path), JsonOpts);
            if (dto is not null)
            {
                _overlay = dto;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load integration settings file");
        }
    }

    private void Rebuild()
    {
        var next = Clone(_seed.Value);
        ApplyOverlay(next, _overlay);
        _current = next;
    }

    private static void ApplyOverlay(SalesBasicOptions target, IntegrationSettingsDto o)
    {
        if (!string.IsNullOrWhiteSpace(o.PublicBaseUrl)) target.PublicBaseUrl = o.PublicBaseUrl.Trim();
        if (o.AllowDemoIntegrations.HasValue) target.AllowDemoIntegrations = o.AllowDemoIntegrations.Value;

        if (!string.IsNullOrWhiteSpace(o.SalesforceClientId)) target.SalesforceClientId = o.SalesforceClientId.Trim();
        if (!string.IsNullOrWhiteSpace(o.SalesforceClientSecret)) target.SalesforceClientSecret = o.SalesforceClientSecret.Trim();
        if (!string.IsNullOrWhiteSpace(o.SalesforceLoginUrl)) target.SalesforceLoginUrl = o.SalesforceLoginUrl.Trim();
        if (o.SalesforceInstanceUrl is not null) target.SalesforceInstanceUrl = o.SalesforceInstanceUrl.Trim();
        if (!string.IsNullOrWhiteSpace(o.SalesforceOAuthScopes)) target.SalesforceOAuthScopes = o.SalesforceOAuthScopes.Trim();

        if (!string.IsNullOrWhiteSpace(o.PlanviewClientId)) target.PlanviewClientId = o.PlanviewClientId.Trim();
        if (!string.IsNullOrWhiteSpace(o.PlanviewClientSecret)) target.PlanviewClientSecret = o.PlanviewClientSecret.Trim();
        if (!string.IsNullOrWhiteSpace(o.PlanviewAuthUrl)) target.PlanviewAuthUrl = o.PlanviewAuthUrl.Trim();
        if (!string.IsNullOrWhiteSpace(o.PlanviewTokenUrl)) target.PlanviewTokenUrl = o.PlanviewTokenUrl.Trim();
        if (!string.IsNullOrWhiteSpace(o.PlanviewApiBaseUrl)) target.PlanviewApiBaseUrl = o.PlanviewApiBaseUrl.Trim();
        if (!string.IsNullOrWhiteSpace(o.PlanviewOAuthScopes)) target.PlanviewOAuthScopes = o.PlanviewOAuthScopes.Trim();
    }

    private static void MergeOverlay(IntegrationSettingsDto target, IntegrationSettingsDto patch)
    {
        if (patch.PublicBaseUrl is not null) target.PublicBaseUrl = patch.PublicBaseUrl;
        if (patch.AllowDemoIntegrations.HasValue) target.AllowDemoIntegrations = patch.AllowDemoIntegrations;

        if (!string.IsNullOrWhiteSpace(patch.SalesforceClientId)) target.SalesforceClientId = patch.SalesforceClientId;
        if (!string.IsNullOrWhiteSpace(patch.SalesforceClientSecret)) target.SalesforceClientSecret = patch.SalesforceClientSecret;
        if (patch.SalesforceLoginUrl is not null) target.SalesforceLoginUrl = patch.SalesforceLoginUrl;
        if (patch.SalesforceInstanceUrl is not null) target.SalesforceInstanceUrl = patch.SalesforceInstanceUrl;
        if (patch.SalesforceOAuthScopes is not null) target.SalesforceOAuthScopes = patch.SalesforceOAuthScopes;

        if (!string.IsNullOrWhiteSpace(patch.PlanviewClientId)) target.PlanviewClientId = patch.PlanviewClientId;
        if (!string.IsNullOrWhiteSpace(patch.PlanviewClientSecret)) target.PlanviewClientSecret = patch.PlanviewClientSecret;
        if (patch.PlanviewAuthUrl is not null) target.PlanviewAuthUrl = patch.PlanviewAuthUrl;
        if (patch.PlanviewTokenUrl is not null) target.PlanviewTokenUrl = patch.PlanviewTokenUrl;
        if (patch.PlanviewApiBaseUrl is not null) target.PlanviewApiBaseUrl = patch.PlanviewApiBaseUrl;
        if (patch.PlanviewOAuthScopes is not null) target.PlanviewOAuthScopes = patch.PlanviewOAuthScopes;
    }

    private static string ResolvePath(string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(path);

    private static SalesBasicOptions Clone(SalesBasicOptions s) => new()
    {
        ProductName = s.ProductName,
        CompanyName = s.CompanyName,
        DataPath = s.DataPath,
        SessionStorePath = s.SessionStorePath,
        CrmStorePath = s.CrmStorePath,
        AnalyticsPath = s.AnalyticsPath,
        UploadsPath = s.UploadsPath,
        LocalVectorPath = s.LocalVectorPath,
        ConnectionsPath = s.ConnectionsPath,
        IntegrationSettingsPath = s.IntegrationSettingsPath,
        AllowDemoIntegrations = s.AllowDemoIntegrations,
        PublicBaseUrl = s.PublicBaseUrl,
        InputTokenCostPer1K = s.InputTokenCostPer1K,
        OutputTokenCostPer1K = s.OutputTokenCostPer1K,
        HandoffFitScoreThreshold = s.HandoffFitScoreThreshold,
        TeamsWebhookUrl = s.TeamsWebhookUrl,
        SqlConnectionString = s.SqlConnectionString,
        UseSqlServer = s.UseSqlServer,
        SqlServerStatus = s.SqlServerStatus,
        AllowDevLogin = s.AllowDevLogin,
        DevAdminEmail = s.DevAdminEmail,
        DevAdminPassword = s.DevAdminPassword,
        SalesforcePortalBaseUrl = s.SalesforcePortalBaseUrl,
        EnableSwagger = s.EnableSwagger,
        AdminApiKey = s.AdminApiKey,
        UseFoundryModels = s.UseFoundryModels,
        AzureOpenAiEndpoint = s.AzureOpenAiEndpoint,
        AzureOpenAiApiKey = s.AzureOpenAiApiKey,
        ChatDeployment = s.ChatDeployment,
        EmbeddingDeployment = s.EmbeddingDeployment,
        FoundryEndpoint = s.FoundryEndpoint,
        FoundryDeployment = s.FoundryDeployment,
        SpeechTtsDeployment = s.SpeechTtsDeployment,
        SpeechSttDeployment = s.SpeechSttDeployment,
        SpeechVoice = s.SpeechVoice,
        AzureSpeechKey = s.AzureSpeechKey,
        AzureSpeechRegion = s.AzureSpeechRegion,
        AzureSpeechVoice = s.AzureSpeechVoice,
        AzureSearchEndpoint = s.AzureSearchEndpoint,
        AzureSearchApiKey = s.AzureSearchApiKey,
        AzureSearchIndexName = s.AzureSearchIndexName,
        EmbeddingDimensions = s.EmbeddingDimensions,
        SalesforceClientId = s.SalesforceClientId,
        SalesforceClientSecret = s.SalesforceClientSecret,
        SalesforceRefreshToken = s.SalesforceRefreshToken,
        SalesforceLoginUrl = s.SalesforceLoginUrl,
        SalesforceInstanceUrl = s.SalesforceInstanceUrl,
        SalesforceOAuthScopes = s.SalesforceOAuthScopes,
        PlanviewClientId = s.PlanviewClientId,
        PlanviewClientSecret = s.PlanviewClientSecret,
        PlanviewAuthUrl = s.PlanviewAuthUrl,
        PlanviewTokenUrl = s.PlanviewTokenUrl,
        PlanviewApiBaseUrl = s.PlanviewApiBaseUrl,
        PlanviewOAuthScopes = s.PlanviewOAuthScopes,
        GraphTenantId = s.GraphTenantId,
        GraphClientId = s.GraphClientId,
        GraphClientSecret = s.GraphClientSecret,
        GraphMailboxUser = s.GraphMailboxUser,
        MeetingDurationMinutes = s.MeetingDurationMinutes,
        EntraAdminConsentScopes = s.EntraAdminConsentScopes,
        CalendlySchedulingUrl = s.CalendlySchedulingUrl,
        CalendlyApiToken = s.CalendlyApiToken,
        CalendlyEventTypeUri = s.CalendlyEventTypeUri,
        CalendlyWebhookSigningKey = s.CalendlyWebhookSigningKey
    };
}
