using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Quote, comparison, switch, and demo requests. Each case confirms the facts
/// the sales team needs, and never invents a final price or an unpublished trial.
/// </summary>
public static partial class SalesBuyerCase
{
    public const string Quote = "quote";
    public const string Compare = "compare";
    public const string Switch = "switch";
    public const string Demo = "demo";

    private static readonly ProductCard[] Products =
    [
        new("AG ONE Safe", ["ag one safe"], "a security and compliance platform for policies, controls, evidence, and audit readiness", ["security", "compliance", "audit", "risk", "iso"]),
        new("AG ONE Hire", ["ag one hire"], "a recruitment platform for requisitions, candidate matching, interviews, and offers", ["hiring", "hire", "recruit", "candidate", "talent"]),
        new("AG ONE Work", ["ag one work"], "a core HR platform for employee records, onboarding, leave, and manager workflows", ["core hr", "employee lifecycle", "onboarding", "leave", "workforce"]),
        new("AG ONE Learn", ["ag one learn"], "a learning platform for training paths, assessments, and mandatory course tracking", ["learning", "training", "course", "lms"]),
        new("AG ONE Dashboard", ["ag one dashboard"], "an executive dashboard for business performance, pipeline, and operational health", ["dashboard", "kpi", "executive"]),
        new("AG ONE City", ["ag one city"], "a digital city operating platform for governance, investment, and citizen services", ["city", "citizen", "municipal"]),
        new("AG ONE Intelligent Workforce Management Suite", ["intelligent workforce", "workforce management suite"], "Hire, Work, and Learn together in one workforce suite", ["workforce suite", "hire work and learn"]),
        new("Planview", ["planview", "adaptivework"], "portfolio and work management. The AG ONE marketplace listing is coming soon", ["portfolio", "project", "ppm", "delivery"]),
        new("Salesforce", ["salesforce", "sales cloud"], "CRM for leads, opportunities, and account relationships. The AG ONE marketplace listing is coming soon", ["crm", "pipeline", "lead"]),
        new("a spreadsheet", ["spreadsheet", "excel", "manual tracker"], "a manual tracker with no published marketplace controls", [])
    ];

    public static string? Detect(string? message)
    {
        var text = ProductNames.Canonical(message).ToLowerInvariant();
        if (text.Length == 0 || IsReserved(text))
        {
            return null;
        }

        if (ContainsAny(text, "quote", "quotation", "request a price", "pricing quote", "price for")
            || (ContainsAny(text, "how much") && SeatPattern().IsMatch(text)))
        {
            return Quote;
        }

        if (ContainsAny(text, "demo", "trial", "proof of concept", "walkthrough", "can we try", "want to try", "try ag one", "try planview", "try salesforce")
            || Regex.IsMatch(text, @"\bpoc\b"))
        {
            return Demo;
        }

        if (ContainsAny(text, "switching from", "switch from", "migrate from", "migrating from",
                "replace our", "replacing our", "move off", "moving off", "currently use",
                "currently using", "we already use", "instead of our"))
        {
            return Switch;
        }

        if (ContainsAny(text, "compare", "comparison", "difference between", "versus", "which is better", "which one fits", "which product fits")
            || Regex.IsMatch(text, @"\bvs\.?\b")
            || (NamedProducts(text).Count >= 2 && ContainsAny(text, " or ", " versus ", " vs ")))
        {
            return Compare;
        }

        return null;
    }

    public static void Begin(ConversationSession session, string kind, string message)
    {
        session.Metadata["buyer-case"] = kind;
        if (kind == Switch
            && !ContainsAny(message.ToLowerInvariant(), "existing customer", "current customer"))
        {
            session.Prospect.IsExistingCustomer = false;
        }

        Remember(session, message);
    }

    public static void Remember(ConversationSession session, string message)
    {
        var text = ProductNames.Canonical(message);
        var lower = text.ToLowerInvariant();
        var products = NamedProducts(lower);
        if (products.Count > 0 && !session.Metadata.ContainsKey("buyer-product"))
        {
            session.Metadata["buyer-product"] = products[0].Name;
        }

        if (products.Count >= 2)
        {
            session.Metadata["buyer-left"] = products[0].Name;
            session.Metadata["buyer-right"] = products[1].Name;
        }
        else if (products.Count == 1 && session.Metadata.GetValueOrDefault("buyer-case") == Compare)
        {
            if (!session.Metadata.ContainsKey("buyer-left"))
            {
                session.Metadata["buyer-left"] = products[0].Name;
            }
            else if (!session.Metadata.ContainsKey("buyer-right")
                     && !products[0].Name.Equals(session.Metadata["buyer-left"], StringComparison.OrdinalIgnoreCase))
            {
                session.Metadata["buyer-right"] = products[0].Name;
            }
        }

        var seats = SeatPattern().Match(lower);
        if (seats.Success && int.TryParse(seats.Groups[1].Value.Replace(",", ""), out var count) && count is > 0 and <= 1_000_000)
        {
            session.Metadata["buyer-seats"] = count.ToString();
        }

        var tool = CurrentTool(text);
        if (!string.IsNullOrWhiteSpace(tool))
        {
            session.Metadata["buyer-tool"] = tool;
            session.Metadata["play-competition"] = tool;
        }

        var because = BecausePattern().Match(message);
        if (because.Success)
        {
            session.Prospect.PainPoint = because.Groups[1].Value.Trim().TrimEnd('.');
        }
        else if (string.IsNullOrWhiteSpace(session.Prospect.PainPoint)
                 && ContainsAny(lower, "manual", "slow", "hard to", "spreadsheet", "pain", "struggle", "cannot", "can't"))
        {
            session.Prospect.PainPoint = message.Trim().TrimEnd('.');
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Timeline))
        {
            if (lower.Contains("this quarter") || lower.Contains("asap") || lower.Contains("this month"))
            {
                session.Prospect.Timeline = lower.Contains("asap") ? "As soon as possible" : lower.Contains("this month") ? "This month" : "This quarter";
            }
            else if (lower.Contains("next quarter") || lower.Contains("next month"))
            {
                session.Prospect.Timeline = lower.Contains("next month") ? "Next month" : "Next quarter";
            }
        }

        var need = OutcomeProduct(lower);
        if (need is not null)
        {
            session.Metadata["buyer-outcome"] = need.Name;
        }
    }

    public static string? NextAsk(ConversationSession session)
    {
        var kind = session.Metadata.GetValueOrDefault("buyer-case");
        return kind switch
        {
            Quote => Missing(session, "buyer-product", "product")
                     ?? Missing(session, "buyer-seats", "seats")
                     ?? CompanyAsk(session),
            Switch => Missing(session, "buyer-tool", "tool")
                      ?? (string.IsNullOrWhiteSpace(session.Prospect.PainPoint) ? "pain" : null)
                      ?? (string.IsNullOrWhiteSpace(session.Prospect.Timeline) ? "timeline" : null)
                      ?? CompanyAsk(session),
            Demo => CompanyAsk(session) ?? EmailAsk(session),
            Compare => CompareAsk(session),
            _ => null
        };
    }

    public static bool CaptureAsk(ConversationSession session, string step, string message)
    {
        var text = message.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        Remember(session, text);
        switch (step)
        {
            case "product":
                if (!session.Metadata.ContainsKey("buyer-product"))
                {
                    var named = NamedProducts(ProductNames.Canonical(text).ToLowerInvariant());
                    if (named.Count == 0 && text.Length is >= 2 and <= 80 && !text.Contains('@'))
                    {
                        session.Metadata["buyer-product"] = text.Trim().TrimEnd('.');
                    }
                }

                return session.Metadata.ContainsKey("buyer-product");
            case "seats":
                if (!session.Metadata.ContainsKey("buyer-seats")
                    && int.TryParse(text.Replace(",", ""), out var seats)
                    && seats is > 0 and <= 1_000_000)
                {
                    session.Metadata["buyer-seats"] = seats.ToString();
                }

                return session.Metadata.ContainsKey("buyer-seats");
            case "company":
                if (text.Contains('@') || text.Length > 80)
                {
                    return false;
                }

                session.Prospect.Company = CleanCompany(text);
                return !string.IsNullOrWhiteSpace(session.Prospect.Company);
            case "email":
                var email = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(part => part.Contains('@'));
                if (string.IsNullOrWhiteSpace(email))
                {
                    return false;
                }

                session.Prospect.Email = email.Trim().TrimEnd('.', ',');
                return true;
            case "tool":
                if (!session.Metadata.ContainsKey("buyer-tool") && text.Length is >= 2 and <= 80 && !text.Contains('@'))
                {
                    session.Metadata["buyer-tool"] = text.Trim().TrimEnd('.');
                    session.Metadata["play-competition"] = session.Metadata["buyer-tool"];
                }

                return session.Metadata.ContainsKey("buyer-tool");
            case "pain":
                if (text.Length is < 3 or > 240 || text.Contains('@'))
                {
                    return false;
                }

                session.Prospect.PainPoint = text.Trim().TrimEnd('.');
                return true;
            case "timeline":
                if (text.Length is < 2 or > 80 || text.Contains('@'))
                {
                    return false;
                }

                session.Prospect.Timeline = text.Trim().TrimEnd('.');
                return true;
            case "pair":
                return session.Metadata.ContainsKey("buyer-left") && session.Metadata.ContainsKey("buyer-right");
            case "outcome":
                if (text.Length is < 3 or > 160)
                {
                    return false;
                }

                session.Metadata["buyer-outcome-text"] = text.Trim().TrimEnd('.');
                Remember(session, text);
                return session.Metadata.ContainsKey("buyer-outcome") || NamedProducts(text.ToLowerInvariant()).Count > 0;
            default:
                return false;
        }
    }

    public static string AskText(string step) => step switch
    {
        "product" => "Which product should the quote cover?",
        "seats" => "How many users or seats should the quote cover?",
        "company" => "Which company is this for?",
        "email" => "What work email should the sales team use for the demo?",
        "tool" => "Which tool are you using today?",
        "pain" => "What is not working with the current tool?",
        "timeline" => "When do you want to switch?",
        "pair" => "Which two products should I compare?",
        "outcome" => "What outcome matters most: security, hiring, core HR, learning, or portfolio delivery?",
        _ => "Please share the missing detail."
    };

    public static string RetryText(string step) => step switch
    {
        "product" => "Please name the product for the quote.",
        "seats" => "Please share the number of users or seats.",
        "company" => "Please share the company name.",
        "email" => "Please share a work email.",
        "tool" => "Please name the tool you use today.",
        "pain" => "Please share what is not working today.",
        "timeline" => "Please share when you want to switch.",
        "pair" => "Please name the two products to compare.",
        "outcome" => "Please say which outcome matters most.",
        _ => "Please share that detail again."
    };

    public static string Opening(ConversationSession session, string? ask)
    {
        var kind = session.Metadata.GetValueOrDefault("buyer-case");
        var lead = kind switch
        {
            Quote => "I can prepare a quote request. I will not set the final price. The sales team confirms the quote.",
            Switch => "I can record the switch and open it for the sales team. I will not promise a migration date.",
            Demo => DemoLead(session),
            Compare => "I can compare the published roles and recommend one path.",
            _ => "I can help with that."
        };
        return ask is null ? lead : lead + " " + AskText(ask);
    }

    public static string ReadyReply(ConversationSession session)
    {
        ApplyRecommendation(session);
        var kind = session.Metadata.GetValueOrDefault("buyer-case");
        var company = session.Prospect.Company ?? "your company";
        return kind switch
        {
            Quote => $"I have the quote request for {Product(session)}, {session.Metadata.GetValueOrDefault("buyer-seats")} users, at {company}. I will not set the final price. The sales team confirms the quote.",
            Switch => $"You are moving from {session.Metadata.GetValueOrDefault("buyer-tool")}. The issue is {session.Prospect.PainPoint}. You want to switch {SpokenTimeline(session.Prospect.Timeline)}. I have opened the switch for {company}. The sales team will confirm the plan.",
            Demo => DemoLead(session) + " Please choose a time from the calendar.",
            Compare => CompareReply(session),
            _ => "Thank you. The sales team can take the next step."
        };
    }

    public static string BookedDemoReply(ConversationSession session, string when) =>
        $"The demo is booked for {when}. I have not started a trial. The sales team will prepare the demo for {session.Prospect.Company}.";

    public static void ApplyRecommendation(ConversationSession session)
    {
        var kind = session.Metadata.GetValueOrDefault("buyer-case");
        var title = kind == Compare ? RecommendedName(session) : session.Metadata.GetValueOrDefault("buyer-product");
        if (string.IsNullOrWhiteSpace(title) || title == "a spreadsheet")
        {
            return;
        }

        var card = Products.FirstOrDefault(product => product.Name.Equals(title, StringComparison.OrdinalIgnoreCase));
        session.Recommendation = new RecommendationResult
        {
            PackageId = title.ToLowerInvariant().Replace(' ', '-'),
            Title = title,
            Vendor = title.StartsWith("AG ONE", StringComparison.OrdinalIgnoreCase) ? "AG ONE" : title,
            Summary = card?.Role ?? title,
            WhyFit = [card?.Role ?? "The buyer asked for this product."]
        };
        session.Metadata["buyer-product"] = title;
    }

    public static bool IsReady(ConversationSession session) =>
        session.Metadata.ContainsKey("buyer-case") && NextAsk(session) is null;

    private static string? CompareAsk(ConversationSession session)
    {
        if (!session.Metadata.ContainsKey("buyer-left") || !session.Metadata.ContainsKey("buyer-right"))
        {
            return "pair";
        }

        return RecommendedName(session) is null ? "outcome" : null;
    }

    private static string CompareReply(ConversationSession session)
    {
        var leftName = session.Metadata.GetValueOrDefault("buyer-left") ?? "the first product";
        var rightName = session.Metadata.GetValueOrDefault("buyer-right") ?? "the second product";
        var left = Card(leftName);
        var right = Card(rightName);
        var recommended = RecommendedName(session) ?? leftName;
        var leftText = left is null ? leftName : $"{Display(left.Name)} is {left.Role}.";
        var rightText = right is null ? rightName : $"{Display(right.Name)} is {right.Role}.";
        return $"{leftText} {rightText} I recommend {recommended}. The sales team confirms commercial terms.";
    }

    private static string? RecommendedName(ConversationSession session)
    {
        var left = Card(session.Metadata.GetValueOrDefault("buyer-left"));
        var right = Card(session.Metadata.GetValueOrDefault("buyer-right"));
        if (left is null || right is null)
        {
            return null;
        }

        if (left.Name == "a spreadsheet")
        {
            return right.Name;
        }

        if (right.Name == "a spreadsheet")
        {
            return left.Name;
        }

        var outcome = session.Metadata.GetValueOrDefault("buyer-outcome");
        if (!string.IsNullOrWhiteSpace(outcome)
            && (outcome.Equals(left.Name, StringComparison.OrdinalIgnoreCase) || outcome.Equals(right.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return outcome;
        }

        var stated = session.Metadata.GetValueOrDefault("buyer-outcome-text")?.ToLowerInvariant() ?? string.Empty;
        if (Fits(left, stated) && !Fits(right, stated))
        {
            return left.Name;
        }

        if (Fits(right, stated) && !Fits(left, stated))
        {
            return right.Name;
        }

        return null;
    }

    private static string DemoLead(ConversationSession session)
    {
        var product = session.Metadata.GetValueOrDefault("buyer-product");
        var named = string.IsNullOrWhiteSpace(product) ? "the product" : product;
        if (string.Equals(product, "AG ONE Work", StringComparison.OrdinalIgnoreCase))
        {
            return "AG ONE Work lists a no-charge starter for up to 9 users. I can book a demo, and the sales team confirms access. I will not start a trial for any other product.";
        }

        return $"I can book a demo of {named} with the sales team. The marketplace has not published a trial for this request, so I will not start one.";
    }

    private static string SpokenTimeline(string? timeline)
    {
        var text = (timeline ?? "on the date you named").Trim();
        if (text.StartsWith("This ", StringComparison.Ordinal) || text.StartsWith("Next ", StringComparison.Ordinal) || text.StartsWith("As ", StringComparison.Ordinal))
        {
            return char.ToLowerInvariant(text[0]) + text[1..];
        }

        return text;
    }

    private static string Display(string name) =>
        string.IsNullOrWhiteSpace(name) ? name : char.ToUpperInvariant(name[0]) + name[1..];

    private static string Product(ConversationSession session) =>
        session.Metadata.GetValueOrDefault("buyer-product") ?? "the product";

    private static string? Missing(ConversationSession session, string key, string step) =>
        session.Metadata.ContainsKey(key) ? null : step;

    private static string? CompanyAsk(ConversationSession session) =>
        string.IsNullOrWhiteSpace(session.Prospect.Company) ? "company" : null;

    private static string? EmailAsk(ConversationSession session) =>
        string.IsNullOrWhiteSpace(session.Prospect.Email) || !session.Prospect.Email.Contains('@') ? "email" : null;

    private static bool IsReserved(string text) =>
        text.Contains("demo deck") || text.Contains("demo form") || text.Contains("demosalesbasic");

    private static List<ProductCard> NamedProducts(string lower)
    {
        var found = new List<(int Index, ProductCard Card)>();
        foreach (var product in Products)
        {
            foreach (var alias in product.Aliases)
            {
                var index = lower.IndexOf(alias, StringComparison.Ordinal);
                if (index >= 0)
                {
                    found.Add((index, product));
                    break;
                }
            }
        }

        return found
            .OrderBy(item => item.Index)
            .Select(item => item.Card)
            .DistinctBy(card => card.Name)
            .ToList();
    }

    private static ProductCard? OutcomeProduct(string lower) =>
        Products.FirstOrDefault(product => product.Name != "a spreadsheet" && Fits(product, lower));

    private static bool Fits(ProductCard product, string text) =>
        product.Fit.Any(word => text.Contains(word, StringComparison.Ordinal));

    private static ProductCard? Card(string? name) =>
        Products.FirstOrDefault(product => product.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string? CurrentTool(string message)
    {
        var match = ToolPattern().Match(message);
        if (!match.Success)
        {
            return null;
        }

        var tool = match.Groups[1].Value.Trim().TrimEnd('.', ',', ';');
        tool = Regex.Replace(tool, @"\s+(and|because|since|but)\b.*$", "", RegexOptions.IgnoreCase).Trim();
        return tool.Length is >= 2 and <= 60 ? tool : null;
    }

    private static string CleanCompany(string text)
    {
        var cleaned = text.Trim().TrimEnd('.', ',');
        foreach (var prefix in new[] { "i work at ", "i work for ", "our company is ", "my company is ", "we are ", "the company is " })
        {
            if (cleaned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned[prefix.Length..].Trim();
                break;
            }
        }

        return cleaned;
    }

    private static bool ContainsAny(string text, params string[] phrases) =>
        phrases.Any(phrase => text.Contains(phrase, StringComparison.Ordinal));

    private sealed record ProductCard(string Name, string[] Aliases, string Role, string[] Fit);

    [GeneratedRegex(@"\b(\d{1,3}(?:,\d{3})+|\d{1,6})\s*(?:users?|seats?|licen[cs]es?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SeatPattern();

    [GeneratedRegex(@"(?i)\b(?:currently use|currently using|already use|switching from|switch from|migrate from|migrating from|replace(?:ing)?(?: our)?|move off|moving off|instead of(?: our)?)\s+([A-Za-z0-9][A-Za-z0-9&.'+ -]{1,50})")]
    private static partial Regex ToolPattern();

    [GeneratedRegex(@"(?i)\bbecause\s+([^.?!]{3,120})")]
    private static partial Regex BecausePattern();
}
