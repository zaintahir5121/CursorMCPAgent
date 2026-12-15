using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Agents.Discovery;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Agents.Coordinator;

public sealed class SalesCoordinator(
    ISessionStore sessions,
    IEnumerable<IAgent> agents,
    IContentSafetyGate contentSafety,
    ICostMonitor costMonitor,
    ICrmConnector crmConnector,
    ISalesNotifier notifier,
    IAnalyticsSink analytics,
    IOptions<SalesBasicOptions> options,
    ILogger<SalesCoordinator> logger) : ICoordinator
{
    private readonly SalesBasicOptions _options = options.Value;

    public async Task<ChatResponse> StartAsync(string channel = "web", CancellationToken ct = default)
    {
        var session = await sessions.GetOrCreateAsync(null, ct);
        session.Metadata["channel"] = channel;
        session.Stage = ConversationStage.Greeting;

        var welcome = new ChatMessage
        {
            Role = "assistant",
            Agent = "coordinator",
            Content = $"Hi — I'm **{_options.ProductName}**, the {_options.CompanyName} sales advisor.\n\n" +
                      "I can answer Salesforce & Planview questions, recommend license/service packages, and connect you with our sales team.\n\n" +
                      "_I'm an AI assistant. Product answers use approved public sources; commercial quotes are confirmed by sales._",
            QuickReplies = ["Salesforce", "Planview", "Both Salesforce & Planview", "Talk to sales"]
        };
        session.Messages.Add(welcome);
        session.Stage = ConversationStage.Discovery;
        await sessions.SaveAsync(session, ct);

        return ToResponse(session, welcome.Content, "coordinator", welcome.QuickReplies ?? [], costMonitor.Record("start", 0, 40));
    }

    public async Task<ChatResponse> HandleAsync(ChatRequest request, CancellationToken ct = default)
    {
        var session = await sessions.GetOrCreateAsync(request.SessionId, ct);
        session.Metadata["channel"] = request.Channel;

        var safety = await contentSafety.EvaluateAsync(request.Message, ct);
        if (!safety.Allowed)
        {
            var blocked = "I can't help with that request. Ask me about Salesforce, Planview, licensing, or connect with sales.";
            session.Messages.Add(new ChatMessage { Role = "user", Content = request.Message });
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "governance", Content = blocked });
            await sessions.SaveAsync(session, ct);
            var gov = costMonitor.Record("blocked", 20, 20);
            gov.ContentSafe = false;
            gov.Notes = safety.Reason;
            return ToResponse(session, blocked, "governance", ["Ask about Salesforce", "Ask about Planview", "Talk to sales"], gov);
        }

        session.Messages.Add(new ChatMessage { Role = "user", Content = request.Message });

        // Explicit handoff intent
        if (IsHandoffIntent(request.Message))
        {
            DiscoveryAgent.ExtractSignals(session.Prospect, request.Message);
            session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, DiscoveryAgent.Score(session.Prospect));

            if (string.IsNullOrWhiteSpace(session.Prospect.Email) || string.IsNullOrWhiteSpace(session.Prospect.Company))
            {
                var need = "I can connect you with sales right away. Please share your **work email** and **company name** so we can open a Salesforce lead.";
                session.Stage = ConversationStage.Handoff;
                session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "coordinator", Content = need });
                await sessions.SaveAsync(session, ct);
                return ToResponse(session, need, "coordinator", [], costMonitor.Record("handoff-precheck", 30, 40));
            }

            var packet = await CompleteHandoffAsync(session, ct);
            var reply = BuildHandoffReply(packet);
            session.Messages.Add(new ChatMessage { Role = "assistant", Agent = "handoff", Content = reply });
            await sessions.SaveAsync(session, ct);
            return ToResponse(session, reply, "handoff", ["Ask another question", "Start over"], costMonitor.Record("handoff", 80, 120), ready: true);
        }

        var agent = SelectAgent(session, request.Message);
        var result = await agent.HandleAsync(session, request.Message, ct);

        if (result.NextStage is { } stage)
        {
            session.Stage = stage;
        }

        if (result.Recommendation is not null)
        {
            session.Recommendation = result.Recommendation;
        }

        if (result.TriggerHandoff)
        {
            var packet = await CompleteHandoffAsync(session, ct);
            result.Reply = BuildHandoffReply(packet);
            result.Agent = "handoff";
        }

        session.Messages.Add(new ChatMessage
        {
            Role = "assistant",
            Agent = result.Agent,
            Content = result.Reply,
            QuickReplies = result.QuickReplies
        });
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await sessions.SaveAsync(session, ct);

        var governance = costMonitor.Record(result.Agent, EstimateTokens(request.Message), EstimateTokens(result.Reply));
        return ToResponse(session, result.Reply, result.Agent, result.QuickReplies, governance);
    }

    public async Task<HandoffPacket> HandoffAsync(string sessionId, CancellationToken ct = default)
    {
        var session = await sessions.FindAsync(sessionId, ct)
                      ?? throw new InvalidOperationException($"Session '{sessionId}' was not found.");
        return await CompleteHandoffAsync(session, ct);
    }

    private IAgent SelectAgent(ConversationSession session, string message)
    {
        var lower = message.ToLowerInvariant();

        // Prefer recommendation when explicitly asked.
        if (lower.Contains("recommend") || lower.Contains("best option") || lower.Contains("package"))
        {
            return agents.First(a => a.Name == "recommendation");
        }

        if (lower.Contains("licensing") || lower.Contains("compare options") || lower.Contains("edition"))
        {
            return agents.First(a => a.Name == "licensing");
        }

        // Missing discovery fields → discovery first (unless clearly a knowledge question with enough context).
        if (session.Prospect.Interest == VendorFocus.Unknown ||
            (string.IsNullOrWhiteSpace(session.Prospect.Company) && !LooksLikeQuestion(lower)))
        {
            return agents.First(a => a.Name == "discovery");
        }

        var ordered = agents
            .Where(a => a.Name != "discovery" || session.Stage is ConversationStage.Greeting or ConversationStage.Discovery)
            .OrderByDescending(a => a.CanHandle(session, message))
            .ThenBy(a => Priority(a.Name));

        return ordered.First();
    }

    private async Task<HandoffPacket> CompleteHandoffAsync(ConversationSession session, CancellationToken ct)
    {
        session.Stage = ConversationStage.Handoff;
        session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, DiscoveryAgent.Score(session.Prospect));
        session.Prospect.ConsentToContact = true;

        var crm = await crmConnector.UpsertProspectAsync(session, ct);
        session.CrmLeadId = crm.LeadId;
        session.CrmOpportunityId = crm.OpportunityId;

        var summary = BuildSummary(session);
        session.HandoffSummary = summary;

        var packet = new HandoffPacket
        {
            SessionId = session.SessionId,
            Prospect = session.Prospect,
            Recommendation = session.Recommendation,
            Summary = summary,
            TranscriptMarkdown = BuildTranscript(session),
            Crm = crm
        };

        await notifier.NotifyAsync(packet, ct);
        await analytics.PublishHandoffAsync(packet, ct);
        session.Stage = ConversationStage.Closed;
        await sessions.SaveAsync(session, ct);

        logger.LogInformation("Handoff completed for {SessionId} lead={LeadId}", session.SessionId, crm.LeadId);
        return packet;
    }

    private static string BuildHandoffReply(HandoffPacket packet)
    {
        var crm = packet.Crm;
        return $"You're connected with our sales path.\n\n" +
               $"I created Salesforce records for **{packet.Prospect.Company}**:\n" +
               $"• Lead: `{crm?.LeadId}`\n" +
               (string.IsNullOrWhiteSpace(crm?.OpportunityId) ? string.Empty : $"• Opportunity: `{crm.OpportunityId}`\n") +
               $"• Portal: {crm?.PortalUrl}\n\n" +
               "Our sales team has a briefing in Teams/CRM with your transcript and recommendation. " +
               "Someone will follow up using the email you provided.\n\n" +
               $"**Briefing**\n{packet.Summary}";
    }

    private static string BuildSummary(ConversationSession session)
    {
        var p = session.Prospect;
        var rec = session.Recommendation;
        return $"""
                Prospect: {p.FullName ?? "Unknown"} <{p.Email ?? "n/a"}>
                Company: {p.Company ?? "n/a"} ({p.CompanySize ?? "size unknown"})
                Interest: {p.Interest}
                Pain: {p.PainPoint ?? "n/a"}
                Timeline: {p.Timeline ?? "n/a"}
                Fit score: {p.FitScore}
                Recommendation: {(rec is null ? "n/a" : $"{rec.Title} [{rec.PackageId}] list={rec.Currency} {rec.ListPriceMonthly}")}
                """;
    }

    private static string BuildTranscript(ConversationSession session) =>
        string.Join("\n\n", session.Messages.Select(m => $"**{m.Role}**{(m.Agent is null ? "" : $"/{m.Agent}")}: {m.Content}"));

    private static bool IsHandoffIntent(string message)
    {
        var lower = message.ToLowerInvariant();
        return lower.Contains("talk to sales")
               || lower.Contains("connect me")
               || lower.Contains("speak to")
               || lower.Contains("book a meeting")
               || lower.Contains("contact sales")
               || lower.Contains("handoff");
    }

    private static bool LooksLikeQuestion(string lower) =>
        lower.Contains('?') || lower.StartsWith("what") || lower.StartsWith("how") || lower.StartsWith("ask about");

    private static int Priority(string name) => name switch
    {
        "discovery" => 1,
        "knowledge" => 2,
        "recommendation" => 3,
        "licensing" => 4,
        _ => 9
    };

    private static int EstimateTokens(string text) => Math.Max(1, text.Length / 4);

    private static ChatResponse ToResponse(
        ConversationSession session,
        string reply,
        string agent,
        IReadOnlyList<string> quickReplies,
        GovernanceSnapshot governance,
        bool ready = false) => new()
    {
        SessionId = session.SessionId,
        Stage = session.Stage,
        Reply = reply,
        Agent = agent,
        QuickReplies = quickReplies,
        Prospect = session.Prospect,
        Recommendation = session.Recommendation,
        CrmLeadId = session.CrmLeadId,
        ReadyForHandoff = ready || session.Prospect.FitScore >= 60,
        Governance = governance
    };
}
