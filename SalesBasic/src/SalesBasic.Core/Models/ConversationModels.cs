using System.Text.Json.Serialization;
using SalesBasic.Core.Sales;

namespace SalesBasic.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConversationStage
{
    Greeting,
    Discovery,
    Knowledge,
    Recommendation,
    Licensing,
    Qualify,
    BookMeeting,
    Handoff,
    Nurture,
    Deflected,
    Closed
}

[JsonConverter(typeof(JsonStringEnumConverter))]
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
    /// <summary>Diagram drawn under this assistant turn, kept so a resumed chat can show it again.</summary>
    public SalesDiagramView? Diagram { get; set; }
}

public sealed class ProspectProfile
{
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Company { get; set; }
    public string? Role { get; set; }
    public string? CompanySize { get; set; }
    /// <summary>Parsed headcount. A lead qualifies at 500 or more.</summary>
    public int? EmployeeCount { get; set; }
    public VendorFocus Interest { get; set; } = VendorFocus.Unknown;
    public string? PainPoint { get; set; }
    public string? Timeline { get; set; }
    public bool ConsentToContact { get; set; }
    public int FitScore { get; set; }
    public QualificationStatus Qualification { get; set; } = QualificationStatus.Unknown;
    public VisitorSegment Segment { get; set; } = VisitorSegment.Unknown;
    public bool IsVipTargetAccount { get; set; }
    public string? TargetAccountOwner { get; set; }
    public string? AccountGuideId { get; set; }
    public string? CampaignSource { get; set; }
    public bool IsTrialUser { get; set; }
    public bool IsExistingCustomer { get; set; }
    public string? SalesforceAccountId { get; set; }
    public string? SalesforceContactId { get; set; }
    public string? SalesforceContextSummary { get; set; }
    public string? PlanviewCustomerKey { get; set; }
    public string? BoundCustomerKey { get; set; }
    public string? BoundProvider { get; set; }
    public string? PlanviewContextSummary { get; set; }
    public bool PlanviewTenantHealthy { get; set; }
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
    public SdrGoal ActiveGoal { get; set; } = SdrGoal.Engage;
    public ProspectProfile Prospect { get; set; } = new();
    public List<ChatMessage> Messages { get; set; } = [];
    public RecommendationResult? Recommendation { get; set; }
    public QualificationResult? LastQualification { get; set; }
    public BookedMeeting? Meeting { get; set; }
    public IReadOnlyList<MeetingSlot> OfferedSlots { get; set; } = [];
    public string? CrmLeadId { get; set; }
    public string? CrmOpportunityId { get; set; }
    public string? HandoffSummary { get; set; }
    public SlackBriefing? SlackBriefing { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Dictionary<string, string> Metadata { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ChatRequest
{
    public string? SessionId { get; set; }
    public string Message { get; set; } = string.Empty;
    public string Channel { get; set; } = "web";
    /// <summary>auto, or a language code such as ms or ur. Auto follows the customer's words.</summary>
    public string? Language { get; set; }
    public string? CampaignSource { get; set; }
    public string? CompanyDomainHint { get; set; }
    /// <summary>Active connected tenant key (My Domain / customer id) for live SF/PV chat.</summary>
    public string? BoundCustomerKey { get; set; }
    public string? BoundProvider { get; set; }
    public bool FormSubmitted { get; set; }
    public bool IsTrialUser { get; set; }
    public bool IsExistingCustomer { get; set; }
    /// <summary>True when the caller is a signed-in seller who may change survey questions.</summary>
    public bool CanEditSurvey { get; set; }
    /// <summary>Details from the connect-to-a-person form.</summary>
    public LeadFormDetails? LeadForm { get; set; }
}

public sealed class LeadFormDetails
{
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Company { get; set; }
    public string? Phone { get; set; }
    public string? Need { get; set; }
}

public sealed class LeadFormView
{
    public bool Open { get; set; }
    public string Title { get; set; } = "Connect to a person";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Company { get; set; }
    public string? Phone { get; set; }
    public string? Need { get; set; }
}

public sealed class ChatResponse
{
    public string SessionId { get; set; } = string.Empty;
    public ConversationStage Stage { get; set; }
    public SdrGoal ActiveGoal { get; set; }
    public string Reply { get; set; } = string.Empty;
    public string Agent { get; set; } = "coordinator";
    public IReadOnlyList<string> QuickReplies { get; set; } = [];
    public ProspectProfile Prospect { get; set; } = new();
    public RecommendationResult? Recommendation { get; set; }
    public QualificationResult? Qualification { get; set; }
    public IReadOnlyList<MeetingSlot> MeetingSlots { get; set; } = [];
    public BookedMeeting? Meeting { get; set; }
    public string? CrmLeadId { get; set; }
    public bool ReadyForHandoff { get; set; }
    public bool VipAlert { get; set; }
    public GovernanceSnapshot Governance { get; set; } = new();
    /// <summary>In-chat admin-consent connect buttons (Salesforce / Planview).</summary>
    public IReadOnlyList<TenantConnectAction> ConnectActions { get; set; } = [];
    public string? GuideUrl { get; set; }
    /// <summary>Calendly scheduling link for this buyer, prefilled with name, email, and session.</summary>
    public string? SchedulingUrl { get; set; }
    /// <summary>Live deal read for the Sales Basic home: next action, risk, momentum.</summary>
    public DealRead? Deal { get; set; }
    /// <summary>Buying group, mutual close plan, and the usage-based package.</summary>
    public SalesPlay? Play { get; set; }
    /// <summary>New-customer survey card, or the editor when a signed-in seller is changing the questions.</summary>
    public SurveyView? Survey { get; set; }
    /// <summary>True when this start continued an earlier chat instead of opening a blank one.</summary>
    public bool Resumed { get; set; }
    /// <summary>Prior turns to repaint when a chat is resumed.</summary>
    public IReadOnlyList<ChatMessage> History { get; set; } = [];
    /// <summary>Short remembered buyer summary, when memory has facts.</summary>
    public string? MemorySummary { get; set; }
    /// <summary>Robotic form that collects the buyer before a person takes over.</summary>
    public LeadFormView? LeadForm { get; set; }
    /// <summary>Simple diagram that explains the current answer.</summary>
    public SalesDiagramView? Diagram { get; set; }
}

public sealed class SalesDiagramView
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public IReadOnlyList<SalesDiagramNode> Nodes { get; set; } = [];
}

public sealed class SalesDiagramNode
{
    public string Label { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}

/// <summary>UI action that opens Salesforce or Planview admin-consent OAuth for a customer key.</summary>
public sealed class TenantConnectAction
{
    public string Provider { get; set; } = "Salesforce";
    public string Label { get; set; } = "Connect";
    public string CustomerKey { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? LoginHint { get; set; }
    public string StartPath { get; set; } = "/api/connections/salesforce/start";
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
    public string? AccountId { get; set; }
    public string? OpportunityId { get; set; }
    public string? TaskId { get; set; }
    public string? UseCase { get; set; }
    public string Status { get; set; } = "Created";
    public string PortalUrl { get; set; } = string.Empty;
    /// <summary>salesforce-api | local-file</summary>
    public string Source { get; set; } = "local-file";
}

public sealed class ConversionRecord
{
    public string SessionId { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? Company { get; set; }
    public string? Email { get; set; }
    public string? Product { get; set; }
    public string Qualification { get; set; } = string.Empty;
    public int FitScore { get; set; }
    public string? MeetingId { get; set; }
    public string? PackageId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class HandoffPacket
{
    public string SessionId { get; set; } = string.Empty;
    public ProspectProfile Prospect { get; set; } = new();
    public RecommendationResult? Recommendation { get; set; }
    public BookedMeeting? Meeting { get; set; }
    public QualificationResult? Qualification { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string TranscriptMarkdown { get; set; } = string.Empty;
    public CrmUpsertResult? Crm { get; set; }
    public SlackBriefing? Slack { get; set; }
    public string HandoffEvent { get; set; } = "handoff.initiate";
    public string? TeamsCallUrl { get; set; }
    public bool TeamsDelivered { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
