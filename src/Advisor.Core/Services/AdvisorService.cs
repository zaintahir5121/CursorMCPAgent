using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Advisor.Core.Agentic;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Advisor.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Advisor.Core.Services;

public sealed class AdvisorService : IAdvisorService
{
    private static readonly ConcurrentDictionary<string, string> SessionDomainLocks = new();
    private readonly IKnowledgeStore _store;
    private readonly IRagRetriever _rag;
    private readonly IRetrievalTelemetry _routing;
    private readonly IGroundedComposer _composer;
    private readonly IAgentRuntime _agents;
    private readonly AdvisorOptions _options;
    private readonly ILogger<AdvisorService> _logger;

    public AdvisorService(
        IKnowledgeStore store,
        IRagRetriever rag,
        IRetrievalTelemetry routing,
        IGroundedComposer composer,
        IAgentRuntime agents,
        IOptions<AdvisorOptions> options,
        ILogger<AdvisorService> logger)
    {
        _store = store;
        _rag = rag;
        _routing = routing;
        _composer = composer;
        _agents = agents;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AdvisorResponse> AdviseAsync(ChatRequest request, CancellationToken ct = default)
    {
        var sessionId = string.IsNullOrWhiteSpace(request.SessionId)
            ? Guid.NewGuid().ToString("N")
            : request.SessionId!;
        var message = (request.Message ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            return Clarification(sessionId, "Please describe your requirements.",
                ["Is this about Planview or Salesforce?"]);
        }

        var domain = ResolveDomain(message, request.DomainPreference, sessionId);
        if (domain is null)
        {
            return Clarification(sessionId,
                "I need to know which product family this is about.",
                ["Is this about Planview or Salesforce?", "You can also pick a domain chip and resend."]);
        }

        SessionDomainLocks[sessionId] = domain.Value.ToString().ToLowerInvariant();

        if (domain == ProductDomain.Planview && _store.GetPlanviewDiscovery() is { } rules)
            return await AdvisePlanviewAsync(sessionId, message, request, rules, ct);

        var hits = await _rag.RetrieveAsync(message, domain, _options.Rag.TopK, ct);
        var productHits = hits.Where(h => h.Product is not null).ToList();
        if (productHits.Count == 0)
        {
            return Clarification(sessionId,
                $"I searched the {domain} knowledge base but need a bit more detail to recommend confidently.",
                domain == ProductDomain.Planview
                    ? ["How many planners vs viewers?", "Do you need Jira/ADO sync or flow metrics?"]
                    : ["New org or existing Salesforce org?", "Do you need CPQ, Service, or AppExchange apps?"]);
        }

        var primaryProduct = productHits
            .GroupBy(h => h.Product!.Id)
            .Select(g =>
            {
                var product = g.First().Product!;
                var ragScore = g.Max(x => x.Score);
                var nameBoost = NameOverlapBoost(message, product);
                return new { Product = product, Score = ragScore + nameBoost };
            })
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Product.Priority)
            .First().Product;

        var addons = ResolveAddons(primaryProduct, productHits.Select(h => h.Product!).DistinctBy(p => p.Id).ToList());
        var confidence = productHits[0].Score >= 0.45 ? "high" : productHits[0].Score >= 0.2 ? "medium" : "low";
        var handoff = BuildHandoff(domain.Value, message, primaryProduct);

        var response = new AdvisorResponse
        {
            Type = "recommendation",
            Domain = domain.Value.ToString().ToLowerInvariant(),
            Confidence = confidence,
            Summary = Truncate($"Understood: {message}", 280),
            Primary = new PrimaryRecommendation
            {
                ProductId = primaryProduct.Id,
                ProductName = primaryProduct.Name,
                Why = Truncate(primaryProduct.Summary, 160),
                LicenseGuidance = new LicenseGuidance
                {
                    Model = primaryProduct.LicensingModel,
                    Recommendation = Truncate(BuildLicenseRecommendation(primaryProduct), 180),
                    RolesOrTiers = primaryProduct.RolesOrTiers.Select(r => new RoleGuidance
                    {
                        Name = r.Name,
                        WhenToUse = r.WhenToUse
                    }).Take(2).ToList()
                }
            },
            Addons = addons.Take(2).ToList(),
            Tips = primaryProduct.Tips.Take(1).ToList(),
            Citations = BuildCitations(primaryProduct, hits).Take(3).ToList(),
            ClarifyingQuestions = SuggestFollowUps(domain.Value, primaryProduct).Take(1).ToList(),
            SalesHandoff = handoff,
            SessionId = sessionId,
            Retrieved = hits.Take(5).Select(h => new RetrievalHitDto
            {
                ProductId = h.Chunk.ProductId,
                Title = h.Chunk.Title,
                Score = Math.Round(h.Score, 4),
                Snippet = Truncate(h.Chunk.Text, 160)
            }).ToList(),
            Channel = NormalizeChannel(request.Channel),
            Engine = "deterministic",
            RetrievalBackend = _routing.LastBackend
        };

        if (_composer.IsEnabled)
        {
            var grounded = await _composer.TryComposeAsync(message, domain.Value, hits, response, ct);
            if (grounded is not null) response = grounded;
        }

        if (_options.Agentic.Enabled && response.Channel == "internal")
        {
            response.AgentActions = _agents.ListTools(response.Channel)
                .Where(t => t.Enabled)
                .Select(t => t.Name)
                .ToList();
        }

        _logger.LogInformation(
            "AGONEAdvisor advised {Domain}/{Product} via {Engine}/{Retrieval} for session {Session}",
            domain, response.Primary?.ProductId, response.Engine, response.RetrievalBackend, sessionId);
        return response;
    }

    private async Task<AdvisorResponse> AdvisePlanviewAsync(
        string sessionId,
        string message,
        ChatRequest request,
        PlanviewDiscoveryRules rules,
        CancellationToken ct)
    {
        var hits = await _rag.RetrieveAsync(message, ProductDomain.Planview, _options.Rag.TopK, ct);
        var discovery = PlanviewDiscoveryEngine.Assess(message, rules);
        var (productId, productName) = PlanviewDiscoveryEngine.Primary(discovery);
        var product = _store.GetProduct(productId);
        var handoff = BuildPlanviewHandoff(message, discovery);

        var citations = rules.SourceGuides
            .Select(title => new Citation { Title = title })
            .ToList();
        foreach (var hit in hits.Take(4))
        {
            if (citations.Any(c => c.Title == hit.Chunk.Title)) continue;
            citations.Add(new Citation
            {
                Title = hit.Chunk.Title,
                Url = hit.Chunk.Source.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? hit.Chunk.Source : null
            });
        }

        var response = new AdvisorResponse
        {
            Type = "recommendation",
            Domain = "planview",
            Confidence = PlanviewDiscoveryEngine.Confidence(discovery),
            Summary = Truncate(discovery.ProblemRestatement, 280),
            Primary = new PrimaryRecommendation
            {
                ProductId = productId,
                ProductName = productName,
                Why = PlanviewDiscoveryEngine.Why(discovery),
                LicenseGuidance = new LicenseGuidance
                {
                    Model = "hypothesis",
                    Recommendation = "Commercial terms are confirmed by Aventra. This hypothesis is not a price or a seat mix."
                }
            },
            Tips = string.IsNullOrWhiteSpace(discovery.Note) ? [] : [Truncate(discovery.Note, 160)],
            Citations = citations.Take(3).ToList(),
            ClarifyingQuestions = discovery.OpenQuestions.Take(1).ToList(),
            SalesHandoff = handoff,
            SessionId = sessionId,
            Retrieved = hits.Take(3).Select(h => new RetrievalHitDto
            {
                ProductId = h.Chunk.ProductId,
                Title = h.Chunk.Title,
                Score = Math.Round(h.Score, 4),
                Snippet = Truncate(h.Chunk.Text, 120)
            }).ToList(),
            Channel = NormalizeChannel(request.Channel),
            Engine = "deterministic",
            RetrievalBackend = _routing.LastBackend,
            Discovery = discovery,
            Disclaimer = "First-pass hypothesis for a consultant. Not a price quote."
        };

        // Keep discovery payload short for the chat card.
        discovery.OpenQuestions = discovery.OpenQuestions.Take(1).ToList();
        discovery.TriggerPhrases = discovery.TriggerPhrases.Take(3).ToList();
        discovery.Capabilities = discovery.Capabilities.Take(2).ToList();

        if (product is not null && response.Primary is not null)
            response.Primary.ProductId = product.Id;

        if (_composer.IsEnabled)
        {
            var grounded = await _composer.TryComposeAsync(message, ProductDomain.Planview, hits, response, ct);
            if (grounded is not null) response = grounded;
        }

        if (_options.Agentic.Enabled && response.Channel == "internal")
        {
            response.AgentActions = _agents.ListTools(response.Channel)
                .Where(t => t.Enabled)
                .Select(t => t.Name)
                .ToList();
        }

        _logger.LogInformation(
            "AGONEAdvisor Planview hypothesis {Hypothesis}/{Service} via {Engine} for session {Session}",
            discovery.Hypothesis, discovery.ServiceName, response.Engine, sessionId);
        return response;
    }

    private SalesHandoff BuildPlanviewHandoff(string need, DiscoveryAssessment discovery)
    {
        var email = _options.Sales.PlanviewEmail;
        var phone = _options.Sales.PlanviewPhone;
        var name = string.IsNullOrWhiteSpace(_options.Sales.PlanviewContactName)
            ? "Aventra"
            : _options.Sales.PlanviewContactName;
        var subject = $"Aventra discovery handoff — {discovery.Hypothesis}";
        var body = new StringBuilder()
            .AppendLine($"Problem: {need}")
            .AppendLine($"Hypothesis: {discovery.Hypothesis}")
            .AppendLine("Triggered by: " + (discovery.TriggerPhrases.Count == 0 ? "(none yet)" : string.Join(", ", discovery.TriggerPhrases)))
            .AppendLine("Capabilities: " + (discovery.Capabilities.Count == 0 ? "(none yet)" : string.Join("; ", discovery.Capabilities)))
            .AppendLine("Products to validate: " + (discovery.ProductsToValidate.Count == 0 ? "(none yet)" : string.Join(", ", discovery.ProductsToValidate)))
            .AppendLine($"Aventra service: {discovery.ServiceName}")
            .AppendLine(discovery.ServiceWhy)
            .AppendLine("Open questions:")
            .AppendLine(string.Join(Environment.NewLine, discovery.OpenQuestions.Select(q => "- " + q)))
            .AppendLine($"Requested next step: {discovery.HandoffIntent}")
            .AppendLine("Source: AGONEAdvisor")
            .ToString();

        return new SalesHandoff
        {
            Enabled = true,
            ContactName = name,
            Email = email,
            Phone = phone,
            Subject = subject,
            Body = body,
            MailtoUrl = $"mailto:{email}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}",
            TelUrl = string.IsNullOrWhiteSpace(phone) ? string.Empty : $"tel:{Regex.Replace(phone, "[^0-9+]", string.Empty)}"
        };
    }

    private static string NormalizeChannel(string? channel)
        => string.Equals(channel, "internal", StringComparison.OrdinalIgnoreCase) ? "internal" : "customer";

    private ProductDomain? ResolveDomain(string message, string? preference, string sessionId)
    {
        var pref = (preference ?? "auto").Trim().ToLowerInvariant();
        if (pref is "planview") return ProductDomain.Planview;
        if (pref is "salesforce") return ProductDomain.Salesforce;

        if (SessionDomainLocks.TryGetValue(sessionId, out var locked))
        {
            if (locked == "planview") return ProductDomain.Planview;
            if (locked == "salesforce") return ProductDomain.Salesforce;
        }

        // Explicit switch phrases
        if (Regex.IsMatch(message, @"\bswitch to planview\b", RegexOptions.IgnoreCase)) return ProductDomain.Planview;
        if (Regex.IsMatch(message, @"\bswitch to salesforce\b", RegexOptions.IgnoreCase)) return ProductDomain.Salesforce;

        var t = message.ToLowerInvariant();
        var sfScore = CountMatches(t, [
            "salesforce", "appexchange", "sales cloud", "service cloud", "crm", "cpq",
            "revenue cloud", "field service", "commerce cloud", "marketing cloud",
            "experience cloud", "data cloud", "tableau", "opportunity", "lead management"
        ]);
        var pvScore = CountMatches(t, [
            "planview", "portfolio", "portfolios", "adaptivework", "ppm", "ppm pro",
            "projectplace", "agileplace", "projectadvantage", "viz", "hub",
            "okrs", "okr", "kanban", "value stream", "flow metrics", "jira",
            "azure devops", "servicenow", "planner", "planners", "pmo", "capacity planning",
            "strategy-to-delivery", "lean kit", "tasktop"
        ]);

        if (sfScore > pvScore && sfScore > 0) return ProductDomain.Salesforce;
        if (pvScore > sfScore && pvScore > 0) return ProductDomain.Planview;
        if (sfScore == pvScore && sfScore > 0) return null; // ambiguous
        return null;
    }

    private static int CountMatches(string text, IEnumerable<string> needles)
        => needles.Count(n => text.Contains(n, StringComparison.Ordinal));

    private static double NameOverlapBoost(string message, ProductRecord product)
    {
        var t = message.ToLowerInvariant();
        var boost = 0.0;
        if (t.Contains(product.Name.ToLowerInvariant())) boost += 0.35;
        foreach (var kw in product.Keywords)
        {
            if (kw.Length >= 3 && t.Contains(kw, StringComparison.OrdinalIgnoreCase))
                boost += 0.08;
        }
        // Prefer core clouds over generic marketplace when both match
        if (product.Id is "sf-appexchange-catalog")
        {
            if (t.Contains("sales cloud") || t.Contains("cpq") || t.Contains("service cloud") || t.Contains("field service"))
                boost -= 0.6;
        }
        if (product.Id is "sf-sales-cloud" && t.Contains("sales cloud")) boost += 0.4;
        if (product.Id is "sf-revenue-cpq" && (t.Contains("cpq") || t.Contains("revenue"))) boost += 0.45;
        return boost;
    }

    private static List<AddonRecommendation> ResolveAddons(ProductRecord primary, List<ProductRecord> candidates)
    {
        var addons = new List<AddonRecommendation>();
        foreach (var name in primary.AddOns)
        {
            var match = candidates.FirstOrDefault(c =>
                c.Id != primary.Id &&
                c.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                addons.Add(new AddonRecommendation { ProductName = match.Name, Why = Truncate(match.Summary, 180) });
            }
            else
            {
                addons.Add(new AddonRecommendation { ProductName = name, Why = "Common companion based on packaging guidance." });
            }
        }
        return addons.Take(5).ToList();
    }

    private static string BuildLicenseRecommendation(ProductRecord product)
    {
        if (product.RolesOrTiers.Count == 0)
            return "Confirm edition/entitlement mix with Sales. Exact commercial terms are quote-based.";
        return "License by role/tier rather than a single flat seat type. " +
               string.Join(" ", product.RolesOrTiers.Take(3).Select(r => $"{r.Name} for {r.WhenToUse}."));
    }

    private static List<Citation> BuildCitations(ProductRecord product, IReadOnlyList<RetrievalHit> hits)
    {
        var citations = new List<Citation>();
        foreach (var url in product.SourceUrls.Take(3))
        {
            citations.Add(new Citation { Title = product.Name, Url = url });
        }
        foreach (var hit in hits.Take(3))
        {
            if (citations.Any(c => c.Title == hit.Chunk.Title)) continue;
            citations.Add(new Citation { Title = hit.Chunk.Title, Url = hit.Chunk.Source.StartsWith("http") ? hit.Chunk.Source : null });
        }
        if (citations.Count == 0)
        {
            citations.Add(new Citation { Title = $"{product.Name} knowledge record", Url = null });
        }
        return citations.Take(5).ToList();
    }

    private static List<string> SuggestFollowUps(ProductDomain domain, ProductRecord product)
    {
        return domain == ProductDomain.Planview
            ? [$"How many full users vs viewers for {product.Name}?", "Do you need Hub integrations or Viz flow metrics?"]
            : ["Is this a new Salesforce org or an edition upgrade?", "Which teams need CPQ vs Service entitlements?"];
    }

    private SalesHandoff BuildHandoff(ProductDomain domain, string need, ProductRecord product)
    {
        var isPv = domain == ProductDomain.Planview;
        var email = isPv ? _options.Sales.PlanviewEmail : _options.Sales.SalesforceEmail;
        var phone = isPv ? _options.Sales.PlanviewPhone : _options.Sales.SalesforcePhone;
        var name = isPv ? _options.Sales.PlanviewContactName : _options.Sales.SalesforceContactName;
        var subject = $"AGONEAdvisor Lead — {product.Name}";
        var body = new StringBuilder()
            .AppendLine($"Need: {need}")
            .AppendLine($"Domain: {domain}")
            .AppendLine($"Recommendation: {product.Name}")
            .AppendLine($"Licensing model: {product.LicensingModel}")
            .AppendLine("Source: AGONEAdvisor")
            .ToString();

        return new SalesHandoff
        {
            Enabled = true,
            ContactName = name,
            Email = email,
            Phone = phone,
            Subject = subject,
            Body = body,
            MailtoUrl = $"mailto:{email}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}",
            TelUrl = string.IsNullOrWhiteSpace(phone) ? string.Empty : $"tel:{Regex.Replace(phone, "[^0-9+]", string.Empty)}"
        };
    }

    private static AdvisorResponse Clarification(string sessionId, string summary, List<string> questions)
        => new()
        {
            Type = "clarification",
            Domain = null,
            Confidence = "low",
            Summary = summary,
            ClarifyingQuestions = questions,
            Tips = ["Pick Planview or Salesforce, or name a product family."],
            Citations = [],
            SessionId = sessionId,
            SalesHandoff = new SalesHandoff { Enabled = false }
        };

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..(max - 1)] + "…";
}
