using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Agents.Knowledge;

public sealed class KnowledgeAgent(IRagAnswerer rag, ILogger<KnowledgeAgent> logger) : IAgent
{
    public string Name => "knowledge";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = ProductNames.Canonical(userMessage).ToLowerInvariant();
        if (lower.Contains("recommend") || lower.Contains("talk to sales") || lower.Contains("connect me with sales")
            || lower.Contains("book a meeting") || lower.Contains("my name is")
            || lower.Contains("connect salesforce") || lower.Contains("connect planview")
            || lower.Contains("connect my org") || lower.Contains("admin consent")
            || lower.Contains("health check") || lower.Contains("what we bought") || lower.Contains("purchased"))
        {
            return false;
        }

        if (BuyerRfp.Mentions(userMessage) || session.Metadata.ContainsKey("rfp-file"))
        {
            return true;
        }

        return session.Stage is ConversationStage.Knowledge
               || lower.Contains('?')
               || lower.Contains("what is")
               || lower.Contains("how does")
               || lower.Contains("difference")
               || lower.Contains("license")
               || lower.Contains("agentforce")
               || lower.Contains("adaptivework")
               || lower.Contains("salesforce")
               || lower.Contains("planview")
               || lower.Contains("sales cloud")
               || lower.Contains("handbook")
               || lower.Contains("manual")
               || lower.Contains("ask about")
               || lower.Contains("tell me about")
               || lower.Contains("explain")
               || AgOneCatalog.Mentions(userMessage);
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        if (BuyerRfp.Mentions(userMessage) && !session.Metadata.ContainsKey("rfp-file") && !userMessage.Contains('?'))
        {
            return new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Knowledge,
                Reply = "Use Upload RFP beside the question box, or open the buyer guide. After the file is in, ask about that requirement and I will answer from the file and the marketplace notes.",
                QuickReplies = ["Open the buyer guide", "What is AG ONE?"],
                GuideUrl = "/buyer-guide.html"
            };
        }

        var vendor = AgOneCatalog.Mentions(userMessage)
            ? null
            : session.Prospect.Interest switch
            {
                VendorFocus.Salesforce => "salesforce",
                VendorFocus.Planview => "planview",
                VendorFocus.Both => null,
                _ => DetectVendor(userMessage)
            };

        var answer = await rag.AnswerAsync(userMessage, vendor, session.Metadata.GetValueOrDefault("buyer-context") ?? BuyerConversation.PromptContext(session, null), ct);
        logger.LogInformation("RAG mode={Mode} llm={Llm} citations={Count} session={SessionId}",
            answer.Mode, answer.UsedLlm, answer.Citations.Count, session.SessionId);

        if (session.Prospect.Interest == VendorFocus.Unknown && vendor is not null)
        {
            session.Prospect.Interest = vendor switch
            {
                "salesforce" => VendorFocus.Salesforce,
                "planview" => VendorFocus.Planview,
                _ => VendorFocus.Unknown
            };
        }

        var reply = answer.Answer.Trim();
        var tenantKey = session.Prospect.BoundCustomerKey
                        ?? session.Metadata.GetValueOrDefault("boundCustomerKey");
        var provider = session.Prospect.BoundProvider
                       ?? session.Metadata.GetValueOrDefault("boundProvider");

        var quick = string.IsNullOrWhiteSpace(tenantKey)
            ? new[] { "More details", "Recommend a package", "Book a meeting", "Talk to sales" }
            : new[]
            {
                provider?.Contains("planview", StringComparison.OrdinalIgnoreCase) == true
                    ? "Discuss my Planview tenant"
                    : "Discuss my Salesforce tenant",
                "More details",
                "Recommend a package",
                "Book a meeting"
            };

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            Reply = reply.Trim(),
            QuickReplies = quick,
            ConnectActions = []
        };
    }

    private static string? DetectVendor(string message)
    {
        var lower = ProductNames.Canonical(message).ToLowerInvariant();
        if (lower.Contains("salesforce") || lower.Contains("agentforce") || lower.Contains("sales cloud"))
        {
            return "salesforce";
        }

        if (lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("ppm"))
        {
            return "planview";
        }

        return null;
    }
}
