using System.Text;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Knowledge;

public sealed class KnowledgeAgent(IKnowledgeSearch search, ILogger<KnowledgeAgent> logger) : IAgent
{
    public string Name => "knowledge";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        if (lower.Contains("recommend") || lower.Contains("talk to sales") || lower.Contains("connect me"))
        {
            return false;
        }

        return session.Stage is ConversationStage.Knowledge or ConversationStage.Discovery or ConversationStage.Greeting
               || lower.Contains('?')
               || lower.Contains("what is")
               || lower.Contains("how does")
               || lower.Contains("difference")
               || lower.Contains("license")
               || lower.Contains("agentforce")
               || lower.Contains("adaptivework")
               || lower.Contains("ask about");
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

        var hits = await search.SearchAsync(userMessage, vendor, top: 3, ct);
        logger.LogInformation("Knowledge search for {SessionId} returned {Count} hits", session.SessionId, hits.Count);

        if (hits.Count == 0)
        {
            return new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Knowledge,
                Reply = "I don't have a public-source answer for that yet. I can recommend a partner package or connect you with our sales team for a deeper walkthrough.",
                QuickReplies = ["Recommend a package", "Talk to sales", "Ask about Salesforce", "Ask about Planview"]
            };
        }

        var sb = new StringBuilder();
        sb.AppendLine("Here's what I found from our approved public knowledge base:");
        sb.AppendLine();
        foreach (var hit in hits)
        {
            sb.AppendLine($"**{hit.Title}** ({hit.Vendor})");
            sb.AppendLine(hit.Snippet);
            sb.AppendLine($"_Source: {hit.Source}_");
            sb.AppendLine();
        }

        sb.Append("Want me to turn this into a tailored package recommendation for your team?");

        if (session.Prospect.Interest == VendorFocus.Unknown && vendor is not null)
        {
            session.Prospect.Interest = vendor switch
            {
                "salesforce" => VendorFocus.Salesforce,
                "planview" => VendorFocus.Planview,
                _ => VendorFocus.Unknown
            };
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Recommend a package", "Ask another question", "Talk to sales"]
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
