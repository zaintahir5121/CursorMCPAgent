using System.Text.Json.Serialization;

namespace EnterpriseMcpAdvisor.Models;

// ================= KNOWLEDGE BASE MODELS =================

public sealed class PlanviewKnowledgeBase
{
    public KbMetadata Metadata { get; set; } = new();
    public List<OfferingTier> OfferingTiers { get; set; } = new();
    public List<PlanviewProduct> Products { get; set; } = new();
}

public sealed class KbMetadata
{
    public string KnowledgeBaseId { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string LastUpdated { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> ValueLifecycle { get; set; } = new();
    public List<FitDimensionMetadata> CustomerFitDimensions { get; set; } = new();
    public List<KbSourceLink> Sources { get; set; } = new();
}

public sealed class FitDimensionMetadata
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class KbSourceLink
{
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

public sealed class OfferingTier
{
    public string TierId { get; set; } = string.Empty;
    public int TierNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Tagline { get; set; } = string.Empty;
    public string TargetSegment { get; set; } = string.Empty;
    public List<string> RecommendedProducts { get; set; } = new();
    public List<string> OptionalAddOns { get; set; } = new();
    public List<string> KeyCapabilities { get; set; } = new();
    public string PricingDiscoveryModel { get; set; } = string.Empty;
    public string EstimatedAnnualInvestmentRange { get; set; } = string.Empty;
    public string NvMspSupport { get; set; } = string.Empty;
}

public sealed class PlanviewProduct
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string FormerName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public List<int> RecommendedTiers { get; set; } = new();
    public List<string> LifecycleStages { get; set; } = new();
    public string Summary { get; set; } = string.Empty;
    public List<string> BestFor { get; set; } = new();
    public List<string> Capabilities { get; set; } = new();
    public string LicensingModel { get; set; } = string.Empty;
    public List<string> DiscoveryQuestions { get; set; } = new();
    public string ApiAndAgenticReadiness { get; set; } = string.Empty;
    public List<string> Keywords { get; set; } = new();
    public string SourceUrl { get; set; } = string.Empty;
}

public sealed class ConnectorsKnowledgeBase
{
    public List<ConnectorProfile> Connectors { get; set; } = new();
}

public sealed class ConnectorProfile
{
    public string ConnectorId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string Protocol { get; set; } = string.Empty;
    public List<string> AdvisoryCapabilities { get; set; } = new();
    public List<string> AgenticCapabilities { get; set; } = new();
    public List<ConnectorTierOffering> Offerings { get; set; } = new();
    public List<string> McpTools { get; set; } = new();
    public string SourceUrl { get; set; } = string.Empty;
}

public sealed class ConnectorTierOffering
{
    public string Tier { get; set; } = string.Empty;
    public List<string> Products { get; set; } = new();
    public string Focus { get; set; } = string.Empty;
}

public sealed class KbSearchHit
{
    public string ChunkId { get; set; } = string.Empty;
    public string ConnectorId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Snippet { get; set; } = string.Empty;
    public string LicensingModel { get; set; } = string.Empty;
    public List<int> RecommendedTiers { get; set; } = new();
    public List<string> LifecycleStages { get; set; } = new();
    public double Score { get; set; }
    public string SourceUrl { get; set; } = string.Empty;
    public List<string> MatchedTerms { get; set; } = new();
}

public sealed class KbIngestionRun
{
    public string RunId { get; set; } = string.Empty;
    public DateTimeOffset ExecutedAtUtc { get; set; }
    public string IndexName { get; set; } = "planview-enterprise-advisory-idx";
    public string EmbeddingModel { get; set; } = "text-embedding-3-large (3072-dim)";
    public int TotalSourcesProcessed { get; set; }
    public int TotalChunksIndexed { get; set; }
    public int TotalTokensEstimated { get; set; }
    public string ContentHash { get; set; } = string.Empty;
    public List<KbPipelineStage> Stages { get; set; } = new();
}

public sealed class KbPipelineStage
{
    public int StageNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "Completed";
    public int DurationMs { get; set; }
    public string Summary { get; set; } = string.Empty;
}

// ================= ADVISORY & SCORING MODELS =================

public sealed class CustomerAdvisoryRequest
{
    public string ConnectorTarget { get; set; } = "planview"; // planview | salesforce | outsystems
    public string CustomerName { get; set; } = "Global Manufacturing Corp";
    public string CustomerType { get; set; } = "New Customer"; // New Customer | Existing Customer
    public int UserCount { get; set; } = 120;
    public bool NeedsExecutiveVisibility { get; set; } = true;
    public bool NeedsGlobalResourcePlanning { get; set; } = true;
    public bool NeedsProjectFinancialsAndRedos { get; set; } = true;
    public bool NeedsToolIntegrations { get; set; } = true;
    public bool NeedsAgileOrKanban { get; set; } = false;
    public bool NeedsAiAndAgenticAutomation { get; set; } = true;
    public bool NeedsNvMspProvisioning { get; set; } = true;
    public string ExistingTools { get; set; } = "Jira, Azure DevOps, Salesforce, Excel";
    public string RequirementsText { get; set; } = string.Empty;
}

public sealed class CustomerFitScorecard
{
    public int CapabilityScore { get; set; }
    public string CapabilityReason { get; set; } = string.Empty;
    public int AttentionScore { get; set; }
    public string AttentionReason { get; set; } = string.Empty;
    public int FocusScore { get; set; }
    public string FocusReason { get; set; } = string.Empty;
    public int NvAiAgentScore { get; set; }
    public string NvAiAgentReason { get; set; } = string.Empty;
    public int CompositeScore => (int)Math.Round((CapabilityScore + AttentionScore + FocusScore + NvAiAgentScore) / 4.0);
    public string QualificationBand => CompositeScore >= 82
        ? "Tier-A Strategic Priority Account"
        : CompositeScore >= 65
            ? "Tier-B High-Growth Account"
            : "Tier-C Quick-Start Account";
}

public sealed class LifecycleStageMapping
{
    public string Stage { get; set; } = string.Empty;
    public bool IsCovered { get; set; }
    public string MappedProducts { get; set; } = string.Empty;
    public string BusinessOutcome { get; set; } = string.Empty;
}

public sealed class AdvisoryRecommendationResult
{
    public string ConnectorId { get; set; } = "planview";
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerType { get; set; } = string.Empty;
    public string ExecutionEngine { get; set; } = "Foundry-Grounded Local Engine (Azure AI Foundry Ready)";
    public int RecommendedTierNumber { get; set; }
    public string RecommendedTierName { get; set; } = string.Empty;
    public string TierTagline { get; set; } = string.Empty;
    public int ConfidencePercent { get; set; }
    public string ExecutiveSummary { get; set; } = string.Empty;
    public List<RecommendedProductItem> RecommendedProducts { get; set; } = new();
    public string LicensingDiscoveryGuidance { get; set; } = string.Empty;
    public string EstimatedAnnualInvestment { get; set; } = string.Empty;
    public string NvMspProvisioningPlan { get; set; } = string.Empty;
    public CustomerFitScorecard FitScorecard { get; set; } = new();
    public List<LifecycleStageMapping> LifecycleCoverage { get; set; } = new();
    public List<string> DiscoveryQuestions { get; set; } = new();
    public List<KbSearchHit> GroundedCitations { get; set; } = new();
    public List<string> AgenticUpgradeActions { get; set; } = new();
    public DateTimeOffset GeneratedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RecommendedProductItem
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string RoleInSolution { get; set; } = string.Empty;
    public string LicensingUnit { get; set; } = string.Empty;
    public string FitRationale { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
}

// ================= AGENTIC ACTION MODELS =================

public sealed class AgenticActionResult
{
    public string ActionId { get; set; } = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
    public string ConnectorId { get; set; } = string.Empty;
    public string ToolName { get; set; } = string.Empty;
    public string Status { get; set; } = "Succeeded";
    public string Mode { get; set; } = "Agentic API Simulation (Live Endpoint Ready)";
    public string Headline { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public Dictionary<string, string> OutputMetrics { get; set; } = new();
    public List<string> ExecutionSteps { get; set; } = new();
    public DateTimeOffset ExecutedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

// ================= MCP JSON-RPC 2.0 MODELS =================

public sealed class McpJsonRpcRequest
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; set; } = "2.0";

    [JsonPropertyName("id")]
    public object? Id { get; set; } = 1;

    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    [JsonPropertyName("params")]
    public Dictionary<string, object?>? Params { get; set; }
}

public sealed class McpJsonRpcResponse
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; set; } = "2.0";

    [JsonPropertyName("id")]
    public object? Id { get; set; }

    [JsonPropertyName("result")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public object? Result { get; set; }

    [JsonPropertyName("error")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public McpJsonRpcError? Error { get; set; }
}

public sealed class McpJsonRpcError
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class McpToolDescriptor
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("connector")]
    public string Connector { get; set; } = string.Empty;

    [JsonPropertyName("mode")]
    public string Mode { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("inputSchema")]
    public object InputSchema { get; set; } = new();

    [JsonPropertyName("sampleArguments")]
    public Dictionary<string, object?> SampleArguments { get; set; } = new();
}

public sealed class McpResourceDescriptor
{
    [JsonPropertyName("uri")]
    public string Uri { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("mimeType")]
    public string MimeType { get; set; } = "application/json";

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;
}

public sealed class McpTraceEntry
{
    public string TraceId { get; set; } = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
    public string Method { get; set; } = string.Empty;
    public string ToolOrResource { get; set; } = string.Empty;
    public string Connector { get; set; } = "mcp-core";
    public int DurationMs { get; set; }
    public bool Success { get; set; } = true;
    public string RequestJson { get; set; } = string.Empty;
    public string ResponseJson { get; set; } = string.Empty;
}

// ================= ONE-PAGE AMA CHATBOT MODELS =================

public sealed class ChatAskRequest
{
    public string Question { get; set; } = string.Empty;
    public string ClientAgent { get; set; } = "One-Page Planview AMA Chatbot";
}

public sealed class ChatAskResponse
{
    public string Headline { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public List<string> KeyPoints { get; set; } = new();
    public List<string> MatchedProducts { get; set; } = new();
    public string? RecommendedTier { get; set; }
    public List<KbSearchHit> Citations { get; set; } = new();
    public string Engine { get; set; } = "Central MCP Agent (.NET 8) + Planview Public KB";
    public string McpToolUsed { get; set; } = "planview_ask_kb";
    public bool CanBuildSolution { get; set; } = true;
    public DateTimeOffset GeneratedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ChatMessageItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Role { get; set; } = "assistant"; // "user" | "assistant"
    public string Text { get; set; } = string.Empty;
    public string? Headline { get; set; }
    public List<string> KeyPoints { get; set; } = new();
    public List<string> MatchedProducts { get; set; } = new();
    public string? RecommendedTier { get; set; }
    public List<KbSearchHit> Citations { get; set; } = new();
    public string? Engine { get; set; }
    public string? SourcePrompt { get; set; }
    public bool CanBuildSolution { get; set; }
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
}

// ================= GOVERN -> VALIDATE -> APPROVE -> PUBLISH WORKFLOW MODELS =================

public sealed class WorkflowBuildRequest
{
    public string Prompt { get; set; } = string.Empty;
    public string ClientAgent { get; set; } = "One-Page Planview AMA Chatbot";
    public string TargetType { get; set; } = "Azure VM Showcase";
}

public sealed class WorkflowApprovalRequest
{
    public string ApproverName { get; set; } = "Solution Architect / CTIO Reviewer";
    public string TargetType { get; set; } = "Azure VM Showcase";
    public string Note { get; set; } = "Approved for showcase deployment.";
}

public sealed class WorkflowCheckItem
{
    public string Name { get; set; } = string.Empty;
    public bool Passed { get; set; }
    public string Detail { get; set; } = string.Empty;
}

public sealed class WorkflowAuditEvent
{
    public string Step { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DeliveryWorkflowRun
{
    public string RunId { get; set; } = $"WF-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
    public string Title { get; set; } = string.Empty;
    public string UserPrompt { get; set; } = string.Empty;
    public string ClientAgent { get; set; } = "One-Page Planview AMA Chatbot";
    public string Status { get; set; } = "Built"; // Built | Validated | PendingApproval | ApprovedAndPublished | RevisionRequested
    public string RecommendedTier { get; set; } = string.Empty;
    public string SolutionSummary { get; set; } = string.Empty;
    public List<string> RecommendedProducts { get; set; } = new();
    public List<string> BlueprintArtifacts { get; set; } = new();
    public List<WorkflowCheckItem> ValidationChecks { get; set; } = new();
    public List<KbSearchHit> Citations { get; set; } = new();
    public string? ApproverName { get; set; }
    public string? ApprovalNote { get; set; }
    public string PublishTargetType { get; set; } = "Azure VM Showcase";
    public string? PublishedEndpointUrl { get; set; }
    public string? PublishedVmName { get; set; }
    public List<WorkflowAuditEvent> AuditLog { get; set; } = new();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAtUtc { get; set; }
}

// ================= PARTNER PLANVIEW TENANT HEALTH CHECK (OAUTH 2.0 + PKCE) MODELS =================

public sealed class PartnerCustomerTenant
{
    public string TenantId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string Region { get; set; } = "Malaysia";
    public string PlanviewDomain { get; set; } = string.Empty;
    public string CorporateSsoProvider { get; set; } = "Microsoft Entra ID";
    public string CustomerAdminName { get; set; } = string.Empty;
    public string CustomerAdminEmail { get; set; } = string.Empty;
    public bool AnviMcpEnabled { get; set; }
    public string RenewalDate { get; set; } = string.Empty;
    public int DaysToRenewal { get; set; }
    public decimal AnnualContractValueUsd { get; set; }
    public List<string> SubscribedProducts { get; set; } = new();
}

public sealed class PartnerOAuthInitiateRequest
{
    public string TenantId { get; set; } = string.Empty;
    public bool IncludeAnviMcp { get; set; } = true;
}

public sealed class PartnerOAuthApproveRequest
{
    public string SessionId { get; set; } = string.Empty;
    public bool IncludeAnviMcp { get; set; } = true;
}

public sealed class PartnerHealthCheckRequest
{
    public string TenantId { get; set; } = string.Empty;
    public bool IncludeAnviMcp { get; set; } = true;
    public string? AccessTokenPreview { get; set; }
}

public sealed class OAuthPkceSession
{
    public string SessionId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string PlanviewDomain { get; set; } = string.Empty;
    public string CorporateSsoProvider { get; set; } = string.Empty;
    public string CustomerAdminEmail { get; set; } = string.Empty;
    public string AuthorizationEndpoint { get; set; } = string.Empty;
    public string PkceCodeChallenge { get; set; } = string.Empty;
    public string PkceMethod { get; set; } = "S256";
    public string State { get; set; } = string.Empty;
    public List<string> RequestedReadOnlyScopes { get; set; } = new();
    public string Status { get; set; } = "AwaitingCustomerConsent"; // AwaitingCustomerConsent | TokenIssued
    public string? ScopedAccessTokenPreview { get; set; }
    public int TokenTtlMinutes { get; set; } = 15;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? TokenExpiresAtUtc { get; set; }
}

public sealed class AdminRestApiSnapshot
{
    public string SourceLabel { get; set; } = "3a. Planview Admin & Product REST APIs";
    public int TotalProvisionedUsers { get; set; }
    public int ActiveUsersLast90Days { get; set; }
    public int InactiveOrReadOnlyUsers { get; set; }
    public List<string> AssignedRolesSummary { get; set; } = new();
    public List<string> ModuleRecordsSummary { get; set; } = new();
}

public sealed class AnviMcpUsageSnapshot
{
    public string SourceLabel { get; set; } = "3b. Planview Anvi MCP Server (Optional)";
    public bool IncludedInRun { get; set; }
    public bool CustomerHasAnviEntitlement { get; set; }
    public string MaturityBand { get; set; } = string.Empty;
    public int StrategicVsBasicPercent { get; set; }
    public string PortfolioDepthSummary { get; set; } = string.Empty;
    public List<string> Observations { get; set; } = new();
}

public sealed class PartnerCrmBillingSnapshot
{
    public string SourceLabel { get; set; } = "3c. Your Partner CRM / Billing";
    public int TotalBoughtSeats { get; set; }
    public decimal AnnualContractValueUsd { get; set; }
    public string RenewalDate { get; set; } = string.Empty;
    public int DaysToRenewal { get; set; }
    public List<PurchasedSkuLine> PurchasedSkus { get; set; } = new();
}

public sealed class PurchasedSkuLine
{
    public string ProductName { get; set; } = string.Empty;
    public string LicenseTier { get; set; } = string.Empty;
    public int BoughtSeats { get; set; }
    public int ActiveSeats90d { get; set; }
    public decimal AnnualSpendUsd { get; set; }
}

public sealed class ShelfwareModuleFinding
{
    public string ProductName { get; set; } = string.Empty;
    public string LicenseTier { get; set; } = string.Empty;
    public int BoughtSeats { get; set; }
    public int ActiveSeats90d { get; set; }
    public int UtilizationPercent { get; set; }
    public decimal WastedAnnualSpendUsd { get; set; }
    public string Recommendation { get; set; } = string.Empty;
}

public sealed class OverLicensedUserFinding
{
    public string UserName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string CurrentLicense { get; set; } = string.Empty;
    public string Observed90DayActivity { get; set; } = string.Empty;
    public string RecommendedLicense { get; set; } = string.Empty;
    public decimal EstimatedAnnualSavingsUsd { get; set; }
}

public sealed class UpsellSignalFinding
{
    public string SignalTitle { get; set; } = string.Empty;
    public string EvidenceSource { get; set; } = string.Empty;
    public string ObservedPattern { get; set; } = string.Empty;
    public string RecommendedProduct { get; set; } = string.Empty;
    public decimal EstimatedArrUpliftUsd { get; set; }
    public string Priority { get; set; } = "High";
}

public sealed class PartnerAuditStepTrace
{
    public string StepCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public int DurationMs { get; set; }
    public string Status { get; set; } = "Completed";
}

public sealed class PartnerHealthCheckReport
{
    public string ReportId { get; set; } = string.Empty;
    public bool IsDemoDummyData { get; set; } = true;
    public PartnerCustomerTenant Tenant { get; set; } = new();
    public string OrchestratorRuntime { get; set; } = "Partner Audit Agent (Central MCP Orchestrator — .NET 8 / Azure AI Foundry)";
    public string AuthSummary { get; set; } = string.Empty;
    public string TokenExpiryNote { get; set; } = "Scoped read-only access token auto-expires in 15 minutes (no credentials stored).";
    public AdminRestApiSnapshot AdminRestData { get; set; } = new();
    public AnviMcpUsageSnapshot AnviMcpData { get; set; } = new();
    public PartnerCrmBillingSnapshot PartnerBillingData { get; set; } = new();
    public List<ShelfwareModuleFinding> ShelfwareModules { get; set; } = new();
    public List<OverLicensedUserFinding> OverLicensedUsers { get; set; } = new();
    public List<UpsellSignalFinding> UpsellSignals { get; set; } = new();
    public List<PartnerAuditStepTrace> ExecutionTrace { get; set; } = new();
    public decimal TotalRecoverableWasteUsd { get; set; }
    public decimal TotalUpsellOpportunityUsd { get; set; }
    public int OverallLicenseHealthScore { get; set; }
    public string ExecutiveSummary { get; set; } = string.Empty;
    public DateTimeOffset GeneratedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
