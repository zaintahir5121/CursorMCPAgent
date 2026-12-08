using System.Text.RegularExpressions;
using Advisor.Core.Models;

namespace Advisor.Core.Services;

/// <summary>
/// Turns a customer challenge into a first-pass Planview hypothesis using the Aventra discovery guides.
/// AdaptiveWork and Portfolios are competing hypotheses. User count and organisation size do not decide.
/// </summary>
public static class PlanviewDiscoveryEngine
{
    public const string HypothesisAdaptiveWork = "AdaptiveWork";
    public const string HypothesisPortfolios = "Portfolios";
    public const string HypothesisBoth = "Both";
    public const string HypothesisNeedMore = "NeedMoreEvidence";

    public static DiscoveryAssessment Assess(string message, PlanviewDiscoveryRules rules)
    {
        var text = (message ?? string.Empty).Trim();
        var haystack = text.ToLowerInvariant();
        var adaptive = Match(haystack, rules.SignalRules.FirstOrDefault(r => r.Id == "adaptivework")?.Phrases);
        var portfolios = Match(haystack, rules.SignalRules.FirstOrDefault(r => r.Id == "portfolios")?.Phrases);

        var hypothesis = ResolveHypothesis(haystack, adaptive, portfolios);
        var capabilities = rules.Capabilities
            .Where(c => Match(haystack, c.Phrases).Count > 0)
            .ToList();
        var service = ResolveService(haystack, rules, capabilities);
        var products = ProductsToValidate(hypothesis, capabilities);
        var triggers = TriggersFor(hypothesis, adaptive, portfolios);
        var questions = FollowUps(rules, hypothesis).Take(2).ToList();

        string? note = null;
        if (hypothesis == HypothesisNeedMore && IsSizeOrCountOnly(haystack) && !string.IsNullOrWhiteSpace(rules.ShortcutPhrase))
            note = rules.ShortcutPhrase;

        return new DiscoveryAssessment
        {
            Hypothesis = hypothesis,
            ProblemRestatement = text,
            TriggerPhrases = triggers,
            Capabilities = capabilities.Select(c => c.Capability).Distinct().ToList(),
            ProductsToValidate = products,
            ServiceName = service?.Name ?? "PortfolioNow Advisory",
            ServiceWhy = service?.When ?? "The problem, target operating model, governance, or value case is not yet clear.",
            OpenQuestions = questions,
            HandoffIntent = ResolveHandoff(haystack),
            Note = note
        };
    }

    public static string Why(DiscoveryAssessment discovery)
    {
        var lead = discovery.Hypothesis switch
        {
            HypothesisAdaptiveWork => "AdaptiveWork is the hypothesis because the problem is how work is managed and delivered.",
            HypothesisPortfolios => "Planview Portfolios is the hypothesis because the problem is which investments to prioritise, fund, and align to strategy.",
            HypothesisBoth => "Both AdaptiveWork and Portfolios stay in consideration. Workflow execution and enterprise investment decisions both appear essential, and one product does not automatically cover the other.",
            _ => "There is not enough evidence to choose between how work is delivered and which investments to fund."
        };
        if (discovery.TriggerPhrases.Count > 0)
            lead += " Triggered by: " + string.Join(", ", discovery.TriggerPhrases) + ".";
        return lead + " This is a first-pass hypothesis for a Planview solution consultant to validate.";
    }

    public static (string ProductId, string ProductName) Primary(DiscoveryAssessment discovery) => discovery.Hypothesis switch
    {
        HypothesisAdaptiveWork => ("pv-adaptivework", "Planview AdaptiveWork"),
        HypothesisPortfolios => ("pv-portfolios", "Planview Portfolios"),
        HypothesisBoth => ("pv-mixed-hypothesis", "AdaptiveWork and Portfolios"),
        _ => ("pv-need-evidence", "Need more evidence")
    };

    public static string Confidence(DiscoveryAssessment discovery)
        => discovery.Hypothesis == HypothesisNeedMore ? "low" : "medium";

    private static string ResolveHypothesis(string haystack, List<string> adaptive, List<string> portfolios)
    {
        var adaptiveEssential = IsEssentialNeed(haystack, adaptive);
        var portfoliosEssential = IsEssentialNeed(haystack, portfolios);
        if (adaptiveEssential && portfoliosEssential) return HypothesisBoth;
        if (adaptiveEssential) return HypothesisAdaptiveWork;
        if (portfoliosEssential) return HypothesisPortfolios;
        return HypothesisNeedMore;
    }

    /// <summary>
    /// A mentioned product line counts only when the clause states it as a need.
    /// "We already have an approval workflow, but we need funding decisions" is Portfolios.
    /// </summary>
    private static bool IsEssentialNeed(string haystack, List<string> phrases)
    {
        if (phrases.Count == 0) return false;
        var clauses = Regex.Split(haystack, @"(?:,|;|\.|\bbut\b|\bhowever\b|\balthough\b|\bwhile\b|\bwhereas\b)")
            .Select(c => c.Trim())
            .Where(c => c.Length > 0)
            .ToList();
        if (clauses.Count == 0) clauses.Add(haystack);

        foreach (var phrase in phrases)
        {
            var clause = clauses.FirstOrDefault(c => ContainsPhrase(c, phrase)) ?? haystack;
            if (!IsCurrentStateOnly(clause)) return true;
        }
        return false;
    }

    private static bool IsCurrentStateOnly(string clause)
    {
        var current = Regex.IsMatch(
            clause,
            @"\b(already (have|has|had|use|using)|currently (have|has|use|using)|existing|in place|today we (have|use)|we (already|currently) (have|use))\b",
            RegexOptions.IgnoreCase);
        var requirement = Regex.IsMatch(
            clause,
            @"\b(need|needs|needed|require|required|must|essential|want|looking)\b",
            RegexOptions.IgnoreCase);
        return current && !requirement;
    }

    private static List<string> TriggersFor(string hypothesis, List<string> adaptive, List<string> portfolios)
    {
        IEnumerable<string> selected = hypothesis switch
        {
            HypothesisBoth => adaptive.Concat(portfolios),
            HypothesisAdaptiveWork => adaptive,
            HypothesisPortfolios => portfolios,
            _ => []
        };
        return selected.Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();
    }

    private static DiscoveryServiceRule? ResolveService(
        string haystack,
        PlanviewDiscoveryRules rules,
        List<DiscoveryCapabilityRule> capabilities)
    {
        foreach (var id in new[] { "ai", "care", "launch", "epmo" })
        {
            var rule = rules.Services.FirstOrDefault(s => s.Id == id);
            if (rule is not null && Match(haystack, rule.Phrases).Count > 0) return rule;
        }

        var reportingOnly = capabilities.Count > 0 && capabilities.All(c => c.Id == "executive-reporting");
        var analytics = rules.Services.FirstOrDefault(s => s.Id == "analytics");
        if (reportingOnly && analytics is not null && Match(haystack, analytics.Phrases).Count > 0)
            return analytics;

        return rules.Services.FirstOrDefault(s => s.IsDefault)
               ?? rules.Services.FirstOrDefault(s => s.Id == "advisory");
    }

    private static List<string> ProductsToValidate(string hypothesis, List<DiscoveryCapabilityRule> capabilities)
    {
        var products = new List<string>();
        if (hypothesis is HypothesisAdaptiveWork or HypothesisBoth) products.Add("Planview AdaptiveWork");
        if (hypothesis is HypothesisPortfolios or HypothesisBoth) products.Add("Planview Portfolios");
        foreach (var capability in capabilities)
        {
            foreach (var product in capability.Products)
            {
                if (IsAlternateCoreProduct(hypothesis, product)) continue;
                if (!products.Contains(product, StringComparer.OrdinalIgnoreCase))
                    products.Add(product);
            }
        }
        return products;
    }

    /// <summary>
    /// Some capabilities fit either core product. Once the hypothesis is one of them,
    /// do not add the other as if both were required.
    /// </summary>
    private static bool IsAlternateCoreProduct(string hypothesis, string product)
    {
        var isAdaptive = product.Contains("AdaptiveWork", StringComparison.OrdinalIgnoreCase);
        var isPortfolios = product.Contains("Portfolios", StringComparison.OrdinalIgnoreCase);
        if (hypothesis == HypothesisAdaptiveWork && isPortfolios) return true;
        if (hypothesis == HypothesisPortfolios && isAdaptive) return true;
        return false;
    }

    private static IEnumerable<string> FollowUps(PlanviewDiscoveryRules rules, string hypothesis)
    {
        var key = hypothesis switch
        {
            HypothesisAdaptiveWork => "adaptivework",
            HypothesisPortfolios => "portfolios",
            HypothesisBoth => "both",
            _ => "needMoreEvidence"
        };
        if (rules.FollowUps.TryGetValue(key, out var questions)) return questions;
        return [];
    }

    private static string ResolveHandoff(string haystack)
    {
        if (Regex.IsMatch(haystack, @"\b(pricing|price|quote|quotes|cost|how much)\b", RegexOptions.IgnoreCase))
            return "pricing";
        if (haystack.Contains("workshop", StringComparison.Ordinal))
            return "workshop";
        return "discovery_session";
    }

    private static bool IsSizeOrCountOnly(string haystack)
        => Regex.IsMatch(
            haystack,
            @"\b\d+\s*(users?|planners?|seats?|people|employees?)\b|\b(headcount|company size|organisation size|organization size)\b|\b(large|small|mid-size|midsize)\s+(organisation|organization|company)\b",
            RegexOptions.IgnoreCase);

    private static List<string> Match(string haystack, IEnumerable<string>? phrases)
    {
        var hits = new List<string>();
        if (phrases is null) return hits;
        foreach (var phrase in phrases)
        {
            if (ContainsPhrase(haystack, phrase)) hits.Add(phrase.Trim());
        }
        return hits;
    }

    private static bool ContainsPhrase(string haystack, string phrase)
    {
        phrase = phrase.Trim().ToLowerInvariant();
        if (phrase.Length == 0) return false;
        if (!phrase.Contains(' ') && phrase.Length <= 4)
            return Regex.IsMatch(haystack, $@"\b{Regex.Escape(phrase)}\b", RegexOptions.IgnoreCase);
        return haystack.Contains(phrase, StringComparison.Ordinal);
    }
}
