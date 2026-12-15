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
    public decimal InputTokenCostPer1K { get; set; } = 0.0005m;
    public decimal OutputTokenCostPer1K { get; set; } = 0.0015m;
    public int HandoffFitScoreThreshold { get; set; } = 60;
    public string TeamsWebhookUrl { get; set; } = string.Empty;
    public string SalesforcePortalBaseUrl { get; set; } = "https://login.salesforce.com";
    public bool UseFoundryModels { get; set; } // reserved for Azure AI Foundry wiring
    public string FoundryEndpoint { get; set; } = string.Empty;
    public string FoundryDeployment { get; set; } = "gpt-4o-mini";
}
