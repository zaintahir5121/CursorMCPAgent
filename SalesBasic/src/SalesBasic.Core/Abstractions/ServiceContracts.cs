using SalesBasic.Core.Models;

namespace SalesBasic.Core.Abstractions;

public sealed class SpeechStatus
{
    public bool Tts { get; set; }
    public bool Stt { get; set; }
    public string Provider { get; set; } = "browser";
    public string SttProvider { get; set; } = "browser";
    public string Voice { get; set; } = string.Empty;
    /// <summary>What to deploy or configure when neural speech is not ready.</summary>
    public string? Missing { get; set; }
}

public sealed class SpeechAudio
{
    public byte[] Bytes { get; set; } = [];
    public string ContentType { get; set; } = "audio/mpeg";
}

public sealed class SpeechListenTicket
{
    public string Token { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
}

public sealed class SpeechAvatarTicket
{
    public string Token { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string Voice { get; set; } = string.Empty;
    public string Character { get; set; } = "lisa";
    public string Style { get; set; } = "casual-sitting";
    public IReadOnlyList<string> IceUrls { get; set; } = [];
    public string IceUsername { get; set; } = string.Empty;
    public string IceCredential { get; set; } = string.Empty;
}

public interface ISpeechService
{
    Task<SpeechStatus> GetStatusAsync(CancellationToken ct = default);
    Task<SpeechAudio?> SpeakAsync(string text, CancellationToken ct = default, string? language = null);
    Task<string?> ListenAsync(Stream audio, string contentType, string fileName, CancellationToken ct = default, string? language = null);
    Task<SpeechListenTicket?> IssueListenTicketAsync(CancellationToken ct = default);
    Task<SpeechAvatarTicket?> IssueAvatarTicketAsync(CancellationToken ct = default);
}

public interface IReplyStream
{
    bool IsOpen { get; }
    Task WriteAsync(string eventName, object payload, CancellationToken ct = default);
}

public static class ReplyStreamAmbient
{
    private static readonly AsyncLocal<IReplyStream?> Slot = new();

    public static IReplyStream? Current => Slot.Value;

    public static IDisposable Use(IReplyStream stream)
    {
        var previous = Slot.Value;
        Slot.Value = stream;
        return new Pop(previous);
    }

    private sealed class Pop(IReplyStream? previous) : IDisposable
    {
        public void Dispose() => Slot.Value = previous;
    }
}

public interface ISessionStore
{
    Task<ConversationSession> GetOrCreateAsync(string? sessionId, CancellationToken ct = default);
    Task SaveAsync(ConversationSession session, CancellationToken ct = default);
    Task<ConversationSession?> FindAsync(string sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<ConversationSession>> ListAsync(int take = 50, CancellationToken ct = default);
}

public interface IBuyerMemoryStore
{
    Task<BuyerMemory?> FindAsync(string memoryKey, CancellationToken ct = default);
    Task SaveAsync(BuyerMemory memory, CancellationToken ct = default);
}

public interface IKnowledgeSearch
{
    Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, string? vendor = null, int top = 5, CancellationToken ct = default);
}

public interface IRagAnswerer
{
    Task<RagAnswer> AnswerAsync(string question, string? vendor = null, CancellationToken ct = default);
    Task<RagAnswer> AnswerAsync(string question, string? vendor, string? buyerContext, CancellationToken ct);
}

public interface ISurveyStore
{
    Task<SurveyDefinition> GetAsync(string surveyId, CancellationToken ct = default);
    Task SaveDefinitionAsync(SurveyDefinition definition, CancellationToken ct = default);
    Task<SurveyResponseRecord> GetResponseAsync(string sessionId, CancellationToken ct = default);
    Task SaveResponseAsync(SurveyResponseRecord response, CancellationToken ct = default);
}

public interface IDocumentIngester
{
    Task<DocumentIngestResult> IngestAsync(Stream content, string fileName, string? vendor = null, string? title = null, CancellationToken ct = default, string? source = null);
    Task<IReadOnlyList<DocumentIngestResult>> ListAsync(CancellationToken ct = default);
}

public interface ISalesforceCustomerLookup
{
    Task<SalesforceCustomerContext> LookupAsync(string? email, string? company, string? domainHint = null, CancellationToken ct = default);
    Task<SalesforceHealthReport> HealthCheckAsync(string customerKey, CancellationToken ct = default);
    Task<SalesforceFetchResult> FetchAsync(string customerKey, string resource, int limit = 10, CancellationToken ct = default);
    Task<SalesforceTenantSnapshot> GetSnapshotAsync(string customerKey, CancellationToken ct = default);
}

public interface ICustomerConnectionStore
{
    Task SaveAsync(CustomerTenantConnection connection, CancellationToken ct = default);
    Task<CustomerTenantConnection?> FindAsync(TenantProvider provider, string customerKey, CancellationToken ct = default);
    Task<CustomerTenantConnection?> FindByIdAsync(string connectionId, CancellationToken ct = default);
    Task<IReadOnlyList<CustomerTenantConnection>> ListAsync(TenantProvider? provider = null, CancellationToken ct = default);
    Task<bool> DeleteAsync(string connectionId, CancellationToken ct = default);
}

public interface ITenantOAuthService
{
    OAuthStartResponse StartSalesforceAdminConsent(OAuthStartRequest request);
    OAuthStartResponse StartPlanviewAdminConsent(OAuthStartRequest request);
    OAuthStartResponse StartEntraAdminConsent(OAuthStartRequest request);
    Task<CustomerTenantConnection> CompleteSalesforceAsync(string code, string state, CancellationToken ct = default);
    Task<CustomerTenantConnection> CompletePlanviewAsync(string code, string state, CancellationToken ct = default);
    Task<CustomerTenantConnection> CompleteEntraAsync(string tenant, string state, string? adminConsent, CancellationToken ct = default);
    Task<CustomerTenantConnection> ConnectDemoAsync(DemoConnectRequest request, CancellationToken ct = default);
}

public interface IPlanviewTenantClient
{
    Task<PlanviewHealthReport> HealthCheckAsync(string customerKey, CancellationToken ct = default);
    Task<IReadOnlyList<PlanviewEntitlement>> GetPurchasedAsync(string customerKey, CancellationToken ct = default);
    Task<IReadOnlyList<PlanviewUsageMetric>> GetUsageAsync(string customerKey, CancellationToken ct = default);
    Task<PlanviewTenantSnapshot> GetSnapshotAsync(string customerKey, CancellationToken ct = default);
}

/// <summary>
/// Chat ↔ Salesforce/Planview MCP bridge: invoke tenant MCP tools, then synthesize with the company LLM.
/// </summary>
public interface ITenantMcpBridge
{
    /// <summary>Invoke a single named MCP tool against a connected customer tenant.</summary>
    Task<TenantMcpToolResult> InvokeToolAsync(
        string toolName,
        string customerKey,
        IReadOnlyDictionary<string, string?>? arguments = null,
        CancellationToken ct = default);

    /// <summary>
    /// Route the user question to the right Salesforce/Planview MCP tool(s),
    /// then process the MCP JSON with the company LLM and return a chat-ready answer.
    /// </summary>
    Task<TenantMcpBridgeReply> AnswerViaMcpAsync(
        string customerKey,
        string userQuestion,
        string? preferredProvider = null,
        CancellationToken ct = default);

    IReadOnlyList<string> ListSalesforceTools();
    IReadOnlyList<string> ListPlanviewTools();
}

public interface ICatalogueService
{
    Task<IReadOnlyList<CatalogueSku>> GetAllAsync(CancellationToken ct = default);
    Task<CatalogueSku?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<CatalogueSku>> RecommendAsync(ProspectProfile prospect, CancellationToken ct = default);
    bool IsListedPrice(string skuId, decimal price);
}

public interface IContentSafetyGate
{
    Task<(bool Allowed, string Reason)> EvaluateAsync(string text, CancellationToken ct = default);
}

public interface IPriceGuard
{
    (bool Allowed, string Reason) ValidateRecommendation(RecommendationResult recommendation);
}

public interface ICostMonitor
{
    GovernanceSnapshot Record(string operation, int promptTokens, int completionTokens);
}

public interface ICrmConnector
{
    Task<CrmUpsertResult> UpsertProspectAsync(ConversationSession session, CancellationToken ct = default);
}

public interface ISalesNotifier
{
    Task NotifyAsync(HandoffPacket packet, CancellationToken ct = default);
    Task NotifyEventAsync(SalesTeamAlert alert, CancellationToken ct = default);
}

public interface IOutboundEmailService
{
    Task<EmailSendResult> SendAsync(OutboundEmailMessage message, CancellationToken ct = default);
}

public sealed class OutboundEmailMessage
{
    public string To { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string BodyText { get; set; } = string.Empty;
    public string? BodyHtml { get; set; }
    public string? Cc { get; set; }
}

public sealed class EmailSendResult
{
    public bool Sent { get; set; }
    public string Mode { get; set; } = "none";
    public string Summary { get; set; } = string.Empty;
    public string? Error { get; set; }
}

public interface IAnalyticsSink
{
    Task PublishHandoffAsync(HandoffPacket packet, CancellationToken ct = default);
    Task PublishConversionAsync(ConversionRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<ConversionRecord>> ListConversionsAsync(int take = 80, CancellationToken ct = default);
}

public interface IIcpQualifier
{
    QualificationResult Evaluate(ProspectProfile prospect, string latestMessage);
}

public interface IAccountGuideService
{
    AccountGuide? GetForSegment(VisitorSegment segment);
    AccountGuide? GetById(string guideId);
}

public interface ITargetAccountDirectory
{
    TargetAccount? Find(string? company, string? email, string? domainHint);
}

public interface ICalendlyBooking
{
    Task<string?> PrepareLinkAsync(ProspectProfile prospect, string sessionId, CancellationToken ct = default);
}

public interface IMeetingScheduler
{
    Task<IReadOnlyList<MeetingSlot>> OfferSlotsAsync(ProspectProfile prospect, int count = 3, CancellationToken ct = default);
    Task<BookedMeeting?> BookAsync(string slotId, ProspectProfile prospect, IReadOnlyList<MeetingSlot> offered, CancellationToken ct = default);
    Task<IReadOnlyList<MeetingSlot>> RecoverAbandonedAsync(ProspectProfile prospect, CancellationToken ct = default);
}

public interface IAgent
{
    string Name { get; }
    bool CanHandle(ConversationSession session, string userMessage);
    Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default);
}

public sealed class AgentResult
{
    public string Reply { get; set; } = string.Empty;
    public string Agent { get; set; } = string.Empty;
    public ConversationStage? NextStage { get; set; }
    public SdrGoal? ActiveGoal { get; set; }
    public IReadOnlyList<string> QuickReplies { get; set; } = [];
    public RecommendationResult? Recommendation { get; set; }
    public QualificationResult? Qualification { get; set; }
    public IReadOnlyList<MeetingSlot> MeetingSlots { get; set; } = [];
    public BookedMeeting? Meeting { get; set; }
    public bool TriggerHandoff { get; set; }
    public bool TriggerCrmUpsert { get; set; }
    public IReadOnlyList<TenantConnectAction> ConnectActions { get; set; } = [];
    public string? GuideUrl { get; set; }
    public string? SchedulingUrl { get; set; }
}

public interface ICoordinator
{
    Task<ChatResponse> HandleAsync(ChatRequest request, CancellationToken ct = default);
    Task<ChatResponse> StartAsync(string channel = "web", string? sessionId = null, string? buyerEmail = null, CancellationToken ct = default, string? language = null);
    Task<HandoffPacket> HandoffAsync(string sessionId, CancellationToken ct = default);
    Task<ChatResponse> AttachRfpAsync(string sessionId, Stream content, string fileName, CancellationToken ct = default);
    Task<ChatResponse> FinishCallAsync(string sessionId, CancellationToken ct = default);
}

/// <summary>
/// Writes the short note that follows a spoken sales call.
/// </summary>
public interface ICallNoteWriter
{
    Task<string> WriteAsync(string transcript, string? language, CancellationToken ct = default);
}

/// <summary>
/// Checks a draft sales reply with the model and replaces it when the reply does not make sense.
/// </summary>
public interface IReplyReviewer
{
    Task<string> ReviewAsync(string question, string reply, string agent, string? language, string? conversation, CancellationToken ct = default);
}
