namespace SalesBasic.Core.Options;

public sealed class SalesBasicOptions
{
    public const string SectionName = "SalesBasic";

    public string ProductName { get; set; } = "SalesBasic";
    public string CompanyName { get; set; } = "Avantra Partners";
    public string DataPath { get; set; } = "data";
    public string SessionStorePath { get; set; } = "App_Data/sessions";
    public string CrmStorePath { get; set; } = "App_Data/crm";
    public string AnalyticsPath { get; set; } = "App_Data/analytics";
    public string UploadsPath { get; set; } = "App_Data/uploads";
    public string LocalVectorPath { get; set; } = "App_Data/vectors";
    public string ConnectionsPath { get; set; } = "App_Data/connections";
    /// <summary>Survey definitions and answers. Empty uses a surveys folder next to the session store. SQL Server is used when it is connected.</summary>
    public string SurveysPath { get; set; } = string.Empty;
    public string IntegrationSettingsPath { get; set; } = "App_Data/integration-settings.json";
    /// <summary>
    /// When false (production default), Salesforce/Planview never use demo consent or sample CRM/tenant JSON.
    /// Configure Connected App credentials in appsettings.json (SalesBasic section) or environment variables, then connect for real.
    /// </summary>
    public bool AllowDemoIntegrations { get; set; }
    public string PublicBaseUrl { get; set; } = "http://localhost:5088";
    public decimal InputTokenCostPer1K { get; set; } = 0.0005m;
    public decimal OutputTokenCostPer1K { get; set; } = 0.0015m;
    public int HandoffFitScoreThreshold { get; set; } = 60;
    public string TeamsWebhookUrl { get; set; } = string.Empty;
    /// <summary>SQL Server connection string. Operational data (users, sessions, connections, activity) lives here. Knowledge stays in Azure AI Search.</summary>
    public string SqlConnectionString { get; set; } = string.Empty;
    /// <summary>Set at startup after a live SQL Server probe. Not read from config.</summary>
    public bool UseSqlServer { get; set; }
    public string SqlServerStatus { get; set; } = "not-configured"; // not-configured | ready | unreachable
    /// <summary>Development-only local seller login. Ignored when AllowDevLogin is false.</summary>
    public bool AllowDevLogin { get; set; }
    public string DevAdminEmail { get; set; } = string.Empty;
    public string DevAdminPassword { get; set; } = string.Empty;
    /// <summary>From address for Graph Mail.Send (must be a mailbox the app can send as).</summary>
    public string SalesOutboundFromEmail { get; set; } = string.Empty;
    /// <summary>Optional sales inbox CC on prospect emails / handoff digests.</summary>
    public string SalesTeamNotifyEmail { get; set; } = string.Empty;
    public string SalesforcePortalBaseUrl { get; set; } = "https://login.salesforce.com";
    public bool EnableSwagger { get; set; } = true;
    public string AdminApiKey { get; set; } = string.Empty; // protects session list + uploads when set

    // Azure OpenAI / Foundry
    public bool UseFoundryModels { get; set; }
    public string AzureOpenAiEndpoint { get; set; } = string.Empty;
    public string AzureOpenAiApiKey { get; set; } = string.Empty;
    public string ChatDeployment { get; set; } = "gpt-4.2";
    public string EmbeddingDeployment { get; set; } = "text-embedding-3-large";
    public string FoundryEndpoint { get; set; } = string.Empty; // alias
    public string FoundryDeployment { get; set; } = "gpt-4.2";
    /// <summary>Foundry text-to-speech deployment. Empty tries salesbasic-tts, then gpt-4o-mini-tts.</summary>
    public string SpeechTtsDeployment { get; set; } = string.Empty;
    /// <summary>Foundry speech-to-text deployment. Empty tries salesbasic-stt, then gpt-4o-mini-transcribe.</summary>
    public string SpeechSttDeployment { get; set; } = string.Empty;
    /// <summary>Foundry text-to-speech voice. marin is the more natural human voice.</summary>
    public string SpeechVoice { get; set; } = "marin";
    /// <summary>Optional Azure AI Speech resource key. Used when Foundry TTS is not deployed.</summary>
    public string AzureSpeechKey { get; set; } = string.Empty;
    public string AzureSpeechRegion { get; set; } = string.Empty;
    public string AzureSpeechVoice { get; set; } = "en-US-Ava:DragonHDLatestNeural";

    // Azure AI Search
    public string AzureSearchEndpoint { get; set; } = string.Empty;
    public string AzureSearchApiKey { get; set; } = string.Empty;
    public string AzureSearchIndexName { get; set; } = "salesbasic-knowledge";
    public int EmbeddingDimensions { get; set; } = 3072;

    // Salesforce Connected App — prefer admin-consent / auth-code per customer (no username/password)
    public string SalesforceClientId { get; set; } = string.Empty;
    public string SalesforceClientSecret { get; set; } = string.Empty;
    public string SalesforceRefreshToken { get; set; } = string.Empty; // optional global fallback only
    public string SalesforceLoginUrl { get; set; } = "https://login.salesforce.com";
    public string SalesforceInstanceUrl { get; set; } = string.Empty;
    public string SalesforceOAuthScopes { get; set; } = "api refresh_token offline_access";

    // Planview AdaptiveWork / Enterprise One — OAuth app for customer tenants
    public string PlanviewClientId { get; set; } = string.Empty;
    public string PlanviewClientSecret { get; set; } = string.Empty;
    public string PlanviewAuthUrl { get; set; } = "https://app2.planview.com/oauth2/authorize";
    public string PlanviewTokenUrl { get; set; } = "https://app2.planview.com/oauth2/token";
    public string PlanviewApiBaseUrl { get; set; } = "https://api.planview.com";
    public string PlanviewOAuthScopes { get; set; } = "openid profile offline_access entitlements usage";

    // Microsoft Graph calendar + Entra admin consent (multi-tenant app)
    public string GraphTenantId { get; set; } = string.Empty; // partner home tenant; use "organizations" for multi-customer
    public string GraphClientId { get; set; } = string.Empty;
    public string GraphClientSecret { get; set; } = string.Empty;
    public string GraphMailboxUser { get; set; } = string.Empty; // UPN of sales calendar mailbox
    public int MeetingDurationMinutes { get; set; } = 30;
    public string EntraAdminConsentScopes { get; set; } = "https://graph.microsoft.com/.default";

    /// <summary>Public Calendly link, for example https://calendly.com/your-team/sales. This is enough to book.</summary>
    public string CalendlySchedulingUrl { get; set; } = string.Empty;
    /// <summary>Optional. When set, Sales Basic asks Calendly for a one-time scheduling link before falling back to the public URL.</summary>
    public string CalendlyApiToken { get; set; } = string.Empty;
    /// <summary>Optional event type URI. When empty, the token is used to pick the first active event type.</summary>
    public string CalendlyEventTypeUri { get; set; } = string.Empty;
    /// <summary>Signing key from the Calendly webhook subscription. Required for /api/calendly/webhook.</summary>
    public string CalendlyWebhookSigningKey { get; set; } = string.Empty;

    public bool HasAzureOpenAi =>
        !string.IsNullOrWhiteSpace(AzureOpenAiApiKey) &&
        !string.IsNullOrWhiteSpace(EffectiveOpenAiEndpoint);

    public bool HasAzureSpeech =>
        !string.IsNullOrWhiteSpace(AzureSpeechKey) &&
        !string.IsNullOrWhiteSpace(EffectiveSpeechRegion);

    public bool HasAzureSearch =>
        !string.IsNullOrWhiteSpace(AzureSearchEndpoint) &&
        !string.IsNullOrWhiteSpace(AzureSearchApiKey);

    /// <summary>True when Connected App is configured for per-customer OAuth (refresh token optional).</summary>
    public bool HasSalesforceOAuthApp =>
        !string.IsNullOrWhiteSpace(SalesforceClientId) &&
        !string.IsNullOrWhiteSpace(SalesforceClientSecret);

    public bool HasSalesforce =>
        HasSalesforceOAuthApp && !string.IsNullOrWhiteSpace(SalesforceRefreshToken);

    public bool HasPlanviewOAuthApp =>
        !string.IsNullOrWhiteSpace(PlanviewClientId) &&
        !string.IsNullOrWhiteSpace(PlanviewClientSecret);

    public bool HasCalendly =>
        !string.IsNullOrWhiteSpace(CalendlySchedulingUrl) ||
        !string.IsNullOrWhiteSpace(CalendlyApiToken);

    public bool HasGraphCalendar =>
        !string.IsNullOrWhiteSpace(GraphTenantId) &&
        !string.IsNullOrWhiteSpace(GraphClientId) &&
        !string.IsNullOrWhiteSpace(GraphClientSecret) &&
        !string.IsNullOrWhiteSpace(GraphMailboxUser);

    public bool HasEntraAdminConsentApp =>
        !string.IsNullOrWhiteSpace(GraphClientId);

    /// <summary>Microsoft Entra ID OpenID Connect for the sales console (knowledge + connection status).</summary>
    public bool HasEntraSso =>
        !string.IsNullOrWhiteSpace(GraphTenantId) &&
        !string.IsNullOrWhiteSpace(GraphClientId) &&
        !string.IsNullOrWhiteSpace(GraphClientSecret);

    public string EffectiveOpenAiEndpoint =>
        NormalizeOpenAiEndpoint(string.IsNullOrWhiteSpace(AzureOpenAiEndpoint) ? FoundryEndpoint : AzureOpenAiEndpoint);

    /// <summary>Azure Speech region id, for example eastus. Portal display names such as East US are accepted.</summary>
    public string EffectiveSpeechRegion => NormalizeSpeechRegion(AzureSpeechRegion);

    /// <summary>
    /// Speech and chat calls append /openai/deployments to the resource root.
    /// Foundry also shows the OpenAI-compatible URL ending in /openai/v1.
    /// </summary>
    public static string NormalizeOpenAiEndpoint(string? endpoint)
    {
        var value = (endpoint ?? string.Empty).Trim().TrimEnd('/');
        foreach (var suffix in new[] { "/openai/v1", "/openai" })
        {
            if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return value[..^suffix.Length].TrimEnd('/');
            }
        }

        return value;
    }

    public static string NormalizeSpeechRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region))
        {
            return string.Empty;
        }

        var chars = region.Where(ch => !char.IsWhiteSpace(ch) && ch != '-').ToArray();
        return new string(chars).ToLowerInvariant();
    }

    public string EffectiveChatDeployment =>
        string.IsNullOrWhiteSpace(ChatDeployment) ? FoundryDeployment : ChatDeployment;
}
