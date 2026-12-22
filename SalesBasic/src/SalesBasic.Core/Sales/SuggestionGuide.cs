using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Next chips for the chat. They follow the question the person just asked,
/// and a deal move appears only once there is a company to attach it to.
/// </summary>
public static class SuggestionGuide
{
    public static IReadOnlyList<string> Welcome() =>
    [
        "What is AG ONE Safe?",
        "What does AG ONE Hire do?",
        "Book a meeting"
    ];

    public static IReadOnlyList<string> After(string question, string? earlierQuestion, ConversationSession session)
    {
        var source = SalesReplyStyle.WantsMoreDetail(question) && !string.IsNullOrWhiteSpace(earlierQuestion)
            ? earlierQuestion!
            : question;
        var follow = Follow(source);
        if (!SalesReplyStyle.WantsMoreDetail(question))
        {
            follow = new[] { "More details" }.Concat(follow).ToList();
        }

        var deal = DealNudge(session);
        if (deal is not null && follow.All(c => !c.Equals(deal, StringComparison.OrdinalIgnoreCase)))
        {
            follow.Insert(0, deal);
        }

        return follow
            .Where(c => !c.Equals(question.Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();
    }

    public static IReadOnlyList<string> AfterDeal(string kind, ConversationSession session)
    {
        var chips = kind switch
        {
            "coach" => new List<string> { "Draft a follow-up and update the CRM", "Book a meeting" },
            "followup" => new List<string> { "Book a meeting", "Show pipeline risk and momentum" },
            "risk" => new List<string> { "What's the next step on this deal?", "Draft a follow-up and update the CRM" },
            _ => new List<string> { "Draft a follow-up and update the CRM", "Show pipeline risk and momentum" }
        };

        var nudge = DealNudge(session);
        if (nudge is not null)
        {
            chips.Insert(0, nudge);
        }

        return chips.Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
    }

    private static List<string> Follow(string question)
    {
        var q = ProductNames.Canonical(question).ToLowerInvariant();
        if (q.Contains("agentforce"))
        {
            return ["How is Agentforce priced?", "What should we buy?", "Book a meeting"];
        }

        if (q.Contains("hub") || q.Contains("integrat") || (q.Contains("planview") && q.Contains("salesforce")))
        {
            return ["What does Planview Hub do?", "What should we buy?", "Book a meeting"];
        }

        if (q.Contains("adaptivework") || q.Contains("planview") || q.Contains("ppm"))
        {
            return ["How does Planview connect to Salesforce?", "What should we buy?", "Book a meeting"];
        }

        if (q.Contains("licen") || q.Contains("pric") || q.Contains("cost") || q.Contains("what should we buy"))
        {
            return ["Talk to sales", "Book a meeting", "How do Salesforce licenses work?"];
        }

        if (q.Contains("salesforce") || q.Contains("sales cloud"))
        {
            return ["What is Agentforce?", "What should we buy?", "Book a meeting"];
        }

        if (q.Contains("ag one") || q.Contains("marketplace") || q.Contains("safe") || q.Contains("hire") || q.Contains("learn"))
        {
            return ["What should we buy?", "Book a meeting", "Talk to sales"];
        }

        return ["What is AG ONE Safe?", "What is Agentforce?", "Book a meeting"];
    }

    private static string? DealNudge(ConversationSession session)
    {
        if (string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return null;
        }

        var open = SalesPlayAdvisor.Read(session).Gaps.FirstOrDefault(g => !g.Done);
        return open?.Ask;
    }
}
