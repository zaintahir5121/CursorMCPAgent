using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

public sealed class PlayGap
{
    public string Label { get; set; } = string.Empty;
    public bool Done { get; set; }
    public string Ask { get; set; } = string.Empty;
}

public sealed class SalesPlay
{
    public int Ready { get; set; }
    public int ReadyOf { get; set; } = 5;
    public string Headline { get; set; } = string.Empty;
    public IReadOnlyList<PlayGap> Gaps { get; set; } = [];
    public IReadOnlyList<string> ClosePlan { get; set; } = [];
    public string? PackageTitle { get; set; }
    public string? PackageWhy { get; set; }
}

public sealed class UsageFootprint
{
    public string Provider { get; set; } = "none";
    public IReadOnlyList<string> Bought { get; set; } = [];
    public IReadOnlyList<string> Used { get; set; } = [];
    public double? Utilization { get; set; }
    public bool HasSalesforceConnector { get; set; }
    public bool SalesforceLeadHeavy { get; set; }
}

public sealed class ExpansionPick
{
    public CatalogueSku? Sku { get; set; }
    public string Why { get; set; } = string.Empty;
}

/// <summary>
/// Deal-room moves used by Salesforce and Planview sellers: the buying group,
/// a mutual close plan, and a package chosen from what the customer already bought and used.
/// </summary>
public static partial class SalesPlayAdvisor
{
    public static bool Capture(ConversationSession session, string message)
    {
        var stored = false;
        stored |= Take(session, "play-champion", ChampionPattern(), message);
        stored |= Take(session, "play-buyer", BuyerPattern(), message);
        stored |= Take(session, "play-metric", MetricPattern(), message);
        if (Take(session, "play-date", DatePattern(), message) && string.IsNullOrWhiteSpace(session.Prospect.Timeline))
        {
            session.Prospect.Timeline = session.Metadata["play-date"];
            stored = true;
        }
        else if (DatePattern().IsMatch(message) && session.Metadata.ContainsKey("play-date"))
        {
            stored = true;
        }

        stored |= Take(session, "play-competition", CompetitionPattern(), message);
        return stored;
    }

    public static string? Kind(string message)
    {
        var lower = message.ToLowerInvariant();
        if (lower.Contains("buying group") || lower.Contains("economic buyer") || lower.Contains("who else"))
        {
            return "buying";
        }

        if (lower.Contains("close plan") || lower.Contains("mutual plan") || lower.Contains("mutual action"))
        {
            return "close";
        }

        if (lower.Contains("from usage") || lower.Contains("unused seat")
            || (lower.Contains("recommend") && (lower.Contains("bought") || lower.Contains("what they use"))))
        {
            return "expand";
        }

        return null;
    }

    public static SalesPlay Read(ConversationSession session)
    {
        var champion = Clean(session.Metadata.GetValueOrDefault("play-champion"));
        var buyer = Clean(session.Metadata.GetValueOrDefault("play-buyer"));
        var metric = Clean(session.Metadata.GetValueOrDefault("play-metric"));
        var date = Clean(session.Prospect.Timeline ?? session.Metadata.GetValueOrDefault("play-date"));
        var competition = Clean(session.Metadata.GetValueOrDefault("play-competition"));
        var gaps = new List<PlayGap>
        {
            Gap("Champion", champion, "Who is the champion on this deal?"),
            Gap("Economic buyer", buyer, "Who is the economic buyer?"),
            Gap("Metric", metric, "What metric should this deal move?"),
            Gap("Decision date", date, "When do they decide?"),
            Gap("Competition", competition, "Who are they competing with?")
        };
        var ready = gaps.Count(g => g.Done);
        return new SalesPlay
        {
            Ready = ready,
            Headline = $"Deal room {ready}/5",
            Gaps = gaps,
            ClosePlan = Plan(session, champion, buyer, metric, date),
            PackageTitle = Clean(session.Metadata.GetValueOrDefault("play-package")),
            PackageWhy = Clean(session.Metadata.GetValueOrDefault("play-why"))
        };
    }

    public static string Format(SalesPlay play, string kind)
    {
        if (kind == "close")
        {
            var steps = string.Join("\n", play.ClosePlan.Select(s => $"- {s}"));
            return $"""
                    **Answer**
                    Mutual close plan. {play.Headline}. The date and the economic buyer stay on the same page as the champion.

                    {steps}

                    **Next:** Book the step that is still open.
                    """;
        }

        var lines = string.Join("\n", play.Gaps.Select(g => $"- {(g.Done ? g.Label : g.Label + " — still open")}"));
        var next = play.Ready >= play.ReadyOf
            ? "Build the close plan, then recommend from what they bought and used."
            : "Fill the open name, then build the close plan.";
        return $"""
                **Answer**
                {play.Headline}. A Salesforce or Planview deal does not move on one contact.

                {lines}

                **Next:** {next}
                """;
    }

    public static string FormatExpansion(SalesPlay play, UsageFootprint foot, string? leadLine)
    {
        var title = string.IsNullOrWhiteSpace(play.PackageTitle) ? "A package from the catalogue" : play.PackageTitle;
        var bought = foot.Bought.Count == 0 ? "No tenant footprint yet." : string.Join("; ", foot.Bought.Take(3));
        var used = foot.Used.Count == 0 ? "No usage yet." : string.Join("; ", foot.Used.Take(3));
        var lead = string.IsNullOrWhiteSpace(leadLine) ? "Share a work email and company and I will open the lead for the seller." : leadLine;
        return $"""
                **Answer**
                **{title}** will work for this customer. {play.PackageWhy}

                - Bought: {bought}
                - Used: {used}
                - {lead}

                **Next:** The seller can work that lead. Book the economic buyer when the deal room still has an open name.
                """;
    }

    public static ExpansionPick Choose(IReadOnlyList<CatalogueSku> skus, UsageFootprint foot, ProspectProfile prospect)
    {
        CatalogueSku? Find(string id) => skus.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        var interest = prospect.Interest;

        if (foot.Utilization is double usedShare && usedShare < 0.75 && foot.Bought.Count > 0)
        {
            var sku = Find("pv-adaptivework-pro") ?? skus.FirstOrDefault();
            return new ExpansionPick
            {
                Sku = sku,
                Why = $"{Percent(usedShare)} of the purchased seats are assigned. {sku?.Name ?? "The current Planview edition"} will work because the empty seats need a delivery rhythm before a new product is added."
            };
        }

        if (foot.Bought.Count > 0 && !foot.HasSalesforceConnector && interest is VendorFocus.Salesforce or VendorFocus.Both)
        {
            var sku = Find("pv-hub-sf-integration") ?? Find("dual-stack-growth");
            return new ExpansionPick
            {
                Sku = sku,
                Why = $"{sku?.Name ?? "The Salesforce connector"} will work because Planview is already in use and the Salesforce opportunity still has to land in delivery."
            };
        }

        if (foot.HasSalesforceConnector || foot.SalesforceLeadHeavy)
        {
            var sku = Find("sf-agentforce-starter") ?? Find("sf-ent-license-bundle");
            var because = foot.SalesforceLeadHeavy
                ? "Leads are not turning into opportunities."
                : "Planview Hub is already syncing, so the next gain is on the Salesforce motion those projects came from.";
            return new ExpansionPick
            {
                Sku = sku,
                Why = $"{sku?.Name ?? "Agentforce"} will work because {because}"
            };
        }

        var fallback = interest switch
        {
            VendorFocus.Planview => Find("pv-adaptivework-pro"),
            VendorFocus.Both => Find("dual-stack-growth"),
            VendorFocus.Salesforce => Find("sf-ent-license-bundle"),
            _ => Find("sf-ent-license-bundle") ?? skus.FirstOrDefault()
        } ?? skus.FirstOrDefault();

        return new ExpansionPick
        {
            Sku = fallback,
            Why = foot.Bought.Count == 0
                ? $"{fallback?.Name ?? "This package"} is the best fit from the interest on the deal. Connect Salesforce or Planview and I will check it against what they bought and what they used."
                : $"{fallback?.Name ?? "This package"} matches the footprint already on the deal."
        };
    }

    public static void Remember(ConversationSession session, UsageFootprint foot, ExpansionPick pick)
    {
        if (foot.Bought.Count > 0)
        {
            session.Metadata["play-bought"] = string.Join("|", foot.Bought);
        }

        if (foot.Used.Count > 0)
        {
            session.Metadata["play-used"] = string.Join("|", foot.Used);
        }

        if (foot.Utilization is double usedShare)
        {
            session.Metadata["play-util"] = usedShare.ToString("0.00");
        }

        if (pick.Sku is not null)
        {
            session.Metadata["play-package"] = pick.Sku.Name;
            session.Recommendation = new RecommendationResult
            {
                PackageId = pick.Sku.Id,
                Title = pick.Sku.Name,
                Vendor = pick.Sku.Vendor,
                Summary = pick.Sku.Description,
                ListPriceMonthly = pick.Sku.ListPriceMonthly,
                Currency = pick.Sku.Currency,
                WhyFit = [pick.Why]
            };
        }

        if (!string.IsNullOrWhiteSpace(pick.Why))
        {
            session.Metadata["play-why"] = pick.Why;
        }
    }

    private static PlayGap Gap(string name, string? value, string ask) => new()
    {
        Label = string.IsNullOrWhiteSpace(value) ? $"{name} · open" : $"{name} · {value}",
        Done = !string.IsNullOrWhiteSpace(value),
        Ask = string.IsNullOrWhiteSpace(value) ? ask : "Build the mutual close plan"
    };

    private static IReadOnlyList<string> Plan(ConversationSession session, string? champion, string? buyer, string? metric, string? date)
    {
        var company = session.Prospect.Company ?? "this deal";
        var steps = new List<string>();
        steps.Add(string.IsNullOrWhiteSpace(champion)
            ? $"Name the champion at {company} before the next call."
            : $"{champion} runs the inside of the deal. Ask them who else must say yes.");
        steps.Add(string.IsNullOrWhiteSpace(buyer)
            ? "Put the economic buyer on the meeting invite."
            : $"{buyer} owns the money. Confirm the number with them, not only with the champion.");
        steps.Add(string.IsNullOrWhiteSpace(metric)
            ? "Write the one metric this deal has to move."
            : $"Hold the deal to this metric: {metric}.");
        steps.Add(string.IsNullOrWhiteSpace(date)
            ? "Agree a decision date and put it on the mutual plan."
            : $"Decision date is {date}. Do not add a step that slips past it.");
        return steps;
    }

    private static bool Take(ConversationSession session, string key, Regex pattern, string message)
    {
        var match = pattern.Match(message);
        if (!match.Success)
        {
            return false;
        }

        var value = Clean(match.Groups[1].Value);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        session.Metadata[key] = value;
        return true;
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim().Trim('.', ',', ';');
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static string Percent(double share) => $"{Math.Round(share * 100):0}%";

    [GeneratedRegex(@"(?i)\bchampion(?:\s+is|:)\s+([A-Z][A-Za-z.'-]+(?:\s+[A-Z][A-Za-z.'-]+)?)", RegexOptions.Compiled)]
    private static partial Regex ChampionPattern();

    [GeneratedRegex(@"(?i)\b(?:economic buyer|budget owner)\s+is\s+([A-Z][A-Za-z.'-]+(?:\s+[A-Z][A-Za-z.'-]+)?)", RegexOptions.Compiled)]
    private static partial Regex BuyerPattern();

    [GeneratedRegex(@"(?i)\bmetric is\s+([^.\n]{3,60})", RegexOptions.Compiled)]
    private static partial Regex MetricPattern();

    [GeneratedRegex(@"(?i)\b(?:decide by|decision date is)\s+([A-Za-z0-9][^.\n]{1,40})", RegexOptions.Compiled)]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"(?i)\bcompeting with\s+([A-Z][A-Za-z0-9&.'-]+(?:\s+[A-Z][A-Za-z0-9&.'-]+)?)", RegexOptions.Compiled)]
    private static partial Regex CompetitionPattern();
}
