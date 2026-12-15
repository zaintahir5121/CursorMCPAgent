using SalesBasic.Core.Models;

namespace SalesBasic.Core.Abstractions;

public interface ISessionStore
{
    Task<ConversationSession> GetOrCreateAsync(string? sessionId, CancellationToken ct = default);
    Task SaveAsync(ConversationSession session, CancellationToken ct = default);
    Task<ConversationSession?> FindAsync(string sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<ConversationSession>> ListAsync(int take = 50, CancellationToken ct = default);
}

public interface IKnowledgeSearch
{
    Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, string? vendor = null, int top = 5, CancellationToken ct = default);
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
}

public interface IAnalyticsSink
{
    Task PublishHandoffAsync(HandoffPacket packet, CancellationToken ct = default);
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
    public IReadOnlyList<string> QuickReplies { get; set; } = [];
    public RecommendationResult? Recommendation { get; set; }
    public bool TriggerHandoff { get; set; }
}

public interface ICoordinator
{
    Task<ChatResponse> HandleAsync(ChatRequest request, CancellationToken ct = default);
    Task<ChatResponse> StartAsync(string channel = "web", CancellationToken ct = default);
    Task<HandoffPacket> HandoffAsync(string sessionId, CancellationToken ct = default);
}
