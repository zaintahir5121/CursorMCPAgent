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
    public decimal InputTokenCostPer1K { get; set; } = 0.0005m;
    public decimal OutputTokenCostPer1K { get; set; } = 0.0015m;
    public int HandoffFitScoreThreshold { get; set; } = 60;
    public string TeamsWebhookUrl { get; set; } = string.Empty;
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

    // Azure AI Search
    public string AzureSearchEndpoint { get; set; } = string.Empty;
    public string AzureSearchApiKey { get; set; } = string.Empty;
    public string AzureSearchIndexName { get; set; } = "salesbasic-knowledge";
    public int EmbeddingDimensions { get; set; } = 3072;

    // Salesforce Connected App (OAuth refresh token flow)
    public string SalesforceClientId { get; set; } = string.Empty;
    public string SalesforceClientSecret { get; set; } = string.Empty;
    public string SalesforceRefreshToken { get; set; } = string.Empty;
    public string SalesforceLoginUrl { get; set; } = "https://login.salesforce.com";
    public string SalesforceInstanceUrl { get; set; } = string.Empty;

    // Microsoft Graph calendar (best fit for Azure/Entra stack)
    public string GraphTenantId { get; set; } = string.Empty;
    public string GraphClientId { get; set; } = string.Empty;
    public string GraphClientSecret { get; set; } = string.Empty;
    public string GraphMailboxUser { get; set; } = string.Empty; // UPN of sales calendar mailbox
    public int MeetingDurationMinutes { get; set; } = 30;

    public bool HasAzureOpenAi =>
        !string.IsNullOrWhiteSpace(AzureOpenAiApiKey) &&
        !string.IsNullOrWhiteSpace(EffectiveOpenAiEndpoint);

    public bool HasAzureSearch =>
        !string.IsNullOrWhiteSpace(AzureSearchEndpoint) &&
        !string.IsNullOrWhiteSpace(AzureSearchApiKey);

    public bool HasSalesforce =>
        !string.IsNullOrWhiteSpace(SalesforceClientId) &&
        !string.IsNullOrWhiteSpace(SalesforceClientSecret) &&
        !string.IsNullOrWhiteSpace(SalesforceRefreshToken);

    public bool HasGraphCalendar =>
        !string.IsNullOrWhiteSpace(GraphTenantId) &&
        !string.IsNullOrWhiteSpace(GraphClientId) &&
        !string.IsNullOrWhiteSpace(GraphClientSecret) &&
        !string.IsNullOrWhiteSpace(GraphMailboxUser);

    public string EffectiveOpenAiEndpoint =>
        string.IsNullOrWhiteSpace(AzureOpenAiEndpoint) ? FoundryEndpoint : AzureOpenAiEndpoint;

    public string EffectiveChatDeployment =>
        string.IsNullOrWhiteSpace(ChatDeployment) ? FoundryDeployment : ChatDeployment;
}
