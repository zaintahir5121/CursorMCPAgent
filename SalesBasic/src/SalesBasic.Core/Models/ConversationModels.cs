namespace SalesBasic.Core.Models;

public enum ConversationStage
{
    Greeting,
    Discovery,
    Knowledge,
    Recommendation,
    Licensing,
    Handoff,
    Closed
}

public enum VendorFocus
{
    Unknown,
    Salesforce,
    Planview,
    Both
}

public sealed class ChatMessage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Role { get; set; } = "assistant"; // user | assistant | system
    public string Content { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string? Agent { get; set; }
    public IReadOnlyList<string>? QuickReplies { get; set; }
}

public sealed class ProspectProfile
{
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Company { get; set; }
    public string? Role { get; set; }
    public string? CompanySize { get; set; }
    public VendorFocus Interest { get; set; } = VendorFocus.Unknown;
    public string? PainPoint { get; set; }
    public string? Timeline { get; set; }
    public bool ConsentToContact { get; set; }
    public int FitScore { get; set; }
}

public sealed class RecommendationResult
{
    public string PackageId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public decimal? ListPriceMonthly { get; set; }
    public string Currency { get; set; } = "USD";
    public IReadOnlyList<string> WhyFit { get; set; } = [];
    public IReadOnlyList<string> NextSteps { get; set; } = [];
}

public sealed class ConversationSession
{
    public string SessionId { get; set; } = Guid.NewGuid().ToString("N");
    public ConversationStage Stage { get; set; } = ConversationStage.Greeting;
    public ProspectProfile Prospect { get; set; } = new();
    public List<ChatMessage> Messages { get; set; } = [];
    public RecommendationResult? Recommendation { get; set; }
    public string? CrmLeadId { get; set; }
    public string? CrmOpportunityId { get; set; }
    public string? HandoffSummary { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ChatRequest
{
    public string? SessionId { get; set; }
    public string Message { get; set; } = string.Empty;
    public string Channel { get; set; } = "web";
}

public sealed class ChatResponse
{
    public string SessionId { get; set; } = string.Empty;
    public ConversationStage Stage { get; set; }
    public string Reply { get; set; } = string.Empty;
    public string Agent { get; set; } = "coordinator";
    public IReadOnlyList<string> QuickReplies { get; set; } = [];
    public ProspectProfile Prospect { get; set; } = new();
    public RecommendationResult? Recommendation { get; set; }
    public string? CrmLeadId { get; set; }
    public bool ReadyForHandoff { get; set; }
    public GovernanceSnapshot Governance { get; set; } = new();
}

public sealed class GovernanceSnapshot
{
    public bool ContentSafe { get; set; } = true;
    public bool PriceGuardPassed { get; set; } = true;
    public int EstimatedTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public string? Notes { get; set; }
}

public sealed class KnowledgeHit
{
    public string Id { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Snippet { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public double Score { get; set; }
}

public sealed class CatalogueSku
{
    public string Id { get; set; } = string.Empty;
    public string Vendor { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Edition { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal ListPriceMonthly { get; set; }
    public string Currency { get; set; } = "USD";
    public IReadOnlyList<string> Tags { get; set; } = [];
    public IReadOnlyList<string> IdealFor { get; set; } = [];
}

public sealed class CrmUpsertResult
{
    public string LeadId { get; set; } = string.Empty;
    public string? ContactId { get; set; }
    public string? OpportunityId { get; set; }
    public string Status { get; set; } = "Created";
    public string PortalUrl { get; set; } = string.Empty;
}

public sealed class HandoffPacket
{
    public string SessionId { get; set; } = string.Empty;
    public ProspectProfile Prospect { get; set; } = new();
    public RecommendationResult? Recommendation { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string TranscriptMarkdown { get; set; } = string.Empty;
    public CrmUpsertResult? Crm { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
