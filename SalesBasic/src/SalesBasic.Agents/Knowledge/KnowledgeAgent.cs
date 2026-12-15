using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Knowledge;

public sealed class KnowledgeAgent(IRagAnswerer rag, ILogger<KnowledgeAgent> logger) : IAgent
{
    public string Name => "knowledge";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        if (lower.Contains("recommend") || lower.Contains("talk to sales") || lower.Contains("connect me with sales")
            || lower.Contains("book a meeting") || lower.Contains("my name is")
            || lower.Contains("connect salesforce") || lower.Contains("connect planview")
            || lower.Contains("connect my org") || lower.Contains("admin consent")
            || lower.Contains("health check") || lower.Contains("what we bought") || lower.Contains("purchased"))
        {
            return false;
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
               || lower.Contains("explain");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var vendor = session.Prospect.Interest switch
        {
            VendorFocus.Salesforce => "salesforce",
            VendorFocus.Planview => "planview",
            VendorFocus.Both => null,
            _ => DetectVendor(userMessage)
        };

        var answer = await rag.AnswerAsync(userMessage, vendor, ct);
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
        if (!string.IsNullOrWhiteSpace(session.Prospect.SalesforceContextSummary))
        {
            reply += $"\n\n_Linked Salesforce context: {session.Prospect.SalesforceContextSummary}_";
        }
        else if (!string.IsNullOrWhiteSpace(session.Prospect.PlanviewContextSummary))
        {
            reply += $"\n\n_Linked Planview context: {session.Prospect.PlanviewContextSummary}_";
        }

        // Light footer — avoid burying the answer in internal RAG jargon
        reply += answer.Mode switch
        {
            "llm-general" => "\n\n_Answered with company GPT (no handbook match). For live Accounts / usage, connect your Salesforce or Planview tenant._",
            "hybrid-rag" => answer.UsedLlm
                ? "\n\n_Grounded in our knowledge base + company GPT._"
                : "\n\n_From our knowledge base._",
            "empty" => "",
            _ => "\n\n_From our knowledge base._"
        };

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            Reply = reply.Trim(),
            QuickReplies = ["Recommend a package", "Book a meeting", "Talk to sales", "Email me a summary"],
            ConnectActions = []
        };
    }

    private static string? DetectVendor(string message)
    {
        var lower = message.ToLowerInvariant();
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
