using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EnterpriseMcpAdvisor.Models;

namespace EnterpriseMcpAdvisor.Services;

/// <summary>
/// Powers the simple one-page "Ask Me Anything about Planview" chatbot.
/// Answers any user question directly from the Planview Public Knowledge Base
/// (with optional live Azure AI Foundry GPT-4.1 synthesis when configured).
/// </summary>
public sealed class PlanviewChatService
{
    private readonly KnowledgeBaseService _kb;
    private readonly AdvisoryEngineService _advisor;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory? _httpClientFactory;

    public bool IsLiveAzureFoundryConfigured =>
        !string.IsNullOrWhiteSpace(_config["AzureFoundry:Endpoint"]) &&
        !string.IsNullOrWhiteSpace(_config["AzureFoundry:ApiKey"]);

    public PlanviewChatService(
        KnowledgeBaseService kb,
        AdvisoryEngineService advisor,
        IConfiguration config,
        IHttpClientFactory? httpClientFactory = null)
    {
        _kb = kb;
        _advisor = advisor;
        _config = config;
        _httpClientFactory = httpClientFactory;
    }

    public async Task<ChatAskResponse> AskAsync(string question, CancellationToken ct = default)
    {
        var cleanQuestion = (question ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanQuestion))
        {
            return new ChatAskResponse
            {
                Headline = "Ask Me Anything about Planview",
                Answer = "Please enter any question about Planview products, Tier 1/2/3 offerings, licensing & pricing discovery, CTO/CEO dashboards, resource capacity, project financials, NV MSP user provisioning, or MCP integrations.",
                CanBuildSolution = false
            };
        }

        var lower = cleanQuestion.ToLowerInvariant();
        var connectorScope = lower.Contains("salesforce") || lower.Contains("outsystems") ? "all" : "planview";
        var hits = _kb.Search(cleanQuestion, connectorScope, 5);
        if (hits.Count == 0)
        {
            hits = _kb.Search("Planview Portfolios AdaptiveWork ProjectPlace Tier", "planview", 4);
        }

        var response = BuildGroundedAnswer(cleanQuestion, lower, hits);

        // Optional live Azure AI Foundry GPT-4.1 synthesis grounded strictly in retrieved KB hits
        if (IsLiveAzureFoundryConfigured && _httpClientFactory is not null)
        {
            var llmAnswer = await TrySynthesizeWithFoundryAsync(cleanQuestion, hits, ct);
            if (!string.IsNullOrWhiteSpace(llmAnswer))
            {
                response.Answer = llmAnswer;
                response.Engine = $"Azure AI Foundry ({_config["AzureFoundry:DeploymentName"] ?? "gpt-4.1"}) + Planview Public KB";
            }
        }

        return response;
    }

    private ChatAskResponse BuildGroundedAnswer(string question, string lower, List<KbSearchHit> hits)
    {
        var products = _kb.PlanviewKb.Products;
        var tiers = _kb.PlanviewKb.OfferingTiers;

        // 1. Detect specifically mentioned Planview products
        var mentionedProducts = products.Where(p =>
            lower.Contains(p.Name.ToLowerInvariant()) ||
            lower.Contains(p.Name.Replace("Planview ", "").ToLowerInvariant()) ||
            (!string.IsNullOrWhiteSpace(p.FormerName) && lower.Contains(p.FormerName.ToLowerInvariant()))
        ).ToList();

        // 2. Compare multiple specific products (e.g., "difference between AdaptiveWork and PPM Pro")
        if (mentionedProducts.Count >= 2 &&
            (lower.Contains("compare") || lower.Contains("difference") || lower.Contains("vs") || lower.Contains("versus") || lower.Contains("together")))
        {
            var names = string.Join(" vs. ", mentionedProducts.Select(p => p.Name));
            var points = mentionedProducts.Select(p =>
                $"{p.Name} ({p.Category}, Tiers {string.Join("/", p.RecommendedTiers)}): {p.Summary} Licensing: {p.LicensingModel}"
            ).ToList();

            return new ChatAskResponse
            {
                Headline = $"Planview Comparison: {names}",
                Answer = $"Here is how {names} compare based on the Planview Public Knowledge Base, including their best-fit use cases, recommended tiers, and licensing models.",
                KeyPoints = points,
                MatchedProducts = mentionedProducts.Select(p => p.Name).ToList(),
                RecommendedTier = $"Tiers {string.Join(", ", mentionedProducts.SelectMany(p => p.RecommendedTiers).Distinct().OrderBy(x => x))}",
                Citations = hits,
                CanBuildSolution = true
            };
        }

        // 3. Single specific Planview product deep dive (unless specifically asking for pricing/licensing discovery)
        var isPricingIntent = lower.Contains("price") || lower.Contains("pricing") || lower.Contains("cost") ||
                              lower.Contains("license") || lower.Contains("licensing") || lower.Contains("flex") || lower.Contains("aau");
        if (mentionedProducts.Count == 1 &&
            !isPricingIntent &&
            !lower.Contains("tier 1") && !lower.Contains("tier 2") && !lower.Contains("tier 3") &&
            !lower.Contains("all products") && !lower.Contains("recommend"))
        {
            var p = mentionedProducts[0];
            var points = new List<string>
            {
                $"Category & Tiers: {p.Category} — Recommended for {string.Join(", ", p.RecommendedTiers.Select(t => $"Tier {t}"))} ({string.Join(" -> ", p.LifecycleStages)}).",
                $"Best For: {string.Join("; ", p.BestFor.Take(3))}.",
                $"Core Capabilities: {string.Join(" • ", p.Capabilities.Take(4))}.",
                $"Licensing & Discovery Model: {p.LicensingModel}",
                $"API & Agentic Readiness: {p.ApiAndAgenticReadiness}"
            };

            return new ChatAskResponse
            {
                Headline = $"{p.Name}" + (!string.IsNullOrWhiteSpace(p.FormerName) && !p.FormerName.Contains("Current") ? $" (formerly {p.FormerName})" : ""),
                Answer = p.Summary,
                KeyPoints = points,
                MatchedProducts = new List<string> { p.Name },
                RecommendedTier = string.Join(" / ", p.RecommendedTiers.Select(t => $"Tier {t}")),
                Citations = hits,
                CanBuildSolution = true
            };
        }

        // 4. Tier 1 / Tier 2 / Tier 3 comparison or overview
        if (lower.Contains("tier 1") || lower.Contains("tier 2") || lower.Contains("tier 3") ||
            lower.Contains("tiers") || lower.Contains("offering") || lower.Contains("basic") && lower.Contains("enterprise"))
        {
            var points = tiers.Select(t =>
            {
                var prodNames = t.RecommendedProducts
                    .Select(id => products.FirstOrDefault(p => p.Id == id)?.Name ?? id)
                    .ToList();
                return $"{t.Name} ({t.Tagline}) — {t.TargetSegment}. Core Products: {string.Join(", ", prodNames)}. Discovery Range: {t.EstimatedAnnualInvestmentRange}. NV MSP: {t.NvMspSupport}.";
            }).ToList();

            return new ChatAskResponse
            {
                Headline = "Planview 3-Tier Offering Structure (Basic • Advanced • Enterprise)",
                Answer = "Planview solutions are packaged into 3 clear tiers aligned to organizational maturity, user count, executive visibility, and NV MSP onboarding.",
                KeyPoints = points,
                MatchedProducts = new List<string> { "ProjectPlace", "AdaptiveWork", "PPM Pro", "Portfolios", "Viz", "Hub", "Anvi AI" },
                RecommendedTier = "Tier 1 Basic • Tier 2 Advanced • Tier 3 Enterprise",
                Citations = hits,
                CanBuildSolution = true
            };
        }

        // 5. Pricing & Licensing Discovery questions
        if (lower.Contains("price") || lower.Contains("pricing") || lower.Contains("cost") ||
            lower.Contains("license") || lower.Contains("licensing") || lower.Contains("flex") || lower.Contains("aau"))
        {
            return new ChatAskResponse
            {
                Headline = "Planview Licensing & Pricing Discovery Model",
                Answer = "Planview uses role-based and consumption-based enterprise subscriptions rather than flat public list pricing. Our advisory discovery evaluates exact seat roles, package bands, integration flows, and AI units.",
                KeyPoints = new List<string>
                {
                    "Planview Portfolios (FLEX): Priced by Portfolio Management FLEX Users, Admin FLEX Users, Viewers, and Time-Capture users — Base (<=50 FLEX), Standard (<=100 FLEX), or Custom (>100 FLEX). FLEX licenses also unlock ProjectPlace & AgilePlace.",
                    "Tier 1 Basic (ProjectPlace / AgilePlace): Simple all-inclusive per-user seat plans ($15K – $55K/yr indicative for 15–50 seats).",
                    "Tier 2 Advanced (AdaptiveWork / PPM Pro): Role-based tiers (Full, Team, Viewer) + Planview Hub sync flows ($60K – $220K/yr indicative).",
                    "Tier 3 Enterprise (Portfolios + Viz + Hub + Anvi AI): Custom FLEX + Viz data volume + Hub flows + shared annual Anvi AI Units (AAUs) ($250K – $1.2M+/yr indicative).",
                    "Discovery Tip: Ask for total users by role, required integrations (Jira/ADO/Salesforce), and whether CTO/CEO portfolio financials & what-if re-forecasting (redos) are needed."
                },
                MatchedProducts = new List<string> { "Planview Portfolios", "Planview ProjectPlace", "Planview AdaptiveWork", "Planview Anvi AI" },
                RecommendedTier = "Discovery-Sized (Tier 1 / 2 / 3)",
                Citations = hits,
                CanBuildSolution = true
            };
        }

        // 6. NV MSP, User Creation, Fit Scorecard, or Salesforce/OutSystems MCP questions
        if (lower.Contains("msp") || lower.Contains("user creation") || lower.Contains("provision") ||
            lower.Contains("salesforce") || lower.Contains("outsystems") || lower.Contains("mcp") ||
            lower.Contains("copilot") || lower.Contains("publish") || lower.Contains("approval"))
        {
            var points = new List<string>
            {
                "Central MCP Flow: Client Agent (GitHub Copilot / Custom Agent / AMA Chatbot) -> Central MCP Agent (.NET 8 + Azure AI Foundry) -> Public Planview KB (Foundry IQ) -> Govern & Build -> Validate -> Human Approval -> Publish to Azure VM / Live Agent.",
                "NV MSP User Provisioning: Automates customer onboarding via Planview Admin SCIM/REST APIs, assigning FLEX/Admin/Viewer roles and Planview.Me executive dashboards.",
                "Best-Fit Customer Qualification (4 Pillars): Scores prospects on Capability, Attention (CTO/CEO sponsorship), Focus (Planning->Outcome), and NV AI Agent readiness.",
                "Salesforce Connector: Uses Salesforce Hosted MCP Servers for CRM workflow automation and Closed-Won Deal -> Planview Project sync.",
                "OutSystems Connector: Bridges OutSystems Mentor, Enterprise Context Graph, and Agent Guardrails for governed AI SDLC delivery."
            };

            return new ChatAskResponse
            {
                Headline = "Central MCP Architecture, NV MSP Provisioning & Multi-Connector Scale",
                Answer = "Our Central MCP Agent on .NET 8 and Microsoft Azure AI Foundry connects Planview advisory and NV MSP automation with a governed Build -> Validate -> Approve -> Publish pipeline — and scales cleanly to Salesforce and OutSystems.",
                KeyPoints = points,
                MatchedProducts = new List<string> { "Planview Portfolios", "Planview Hub", "Salesforce MCP", "OutSystems AI SDLC" },
                RecommendedTier = "Tier 2 / Tier 3 + Central MCP",
                Citations = hits,
                CanBuildSolution = true
            };
        }

        // 7. Customer Requirement / Recommendation / CTO / CEO / Resources / Financials / Budgets
        if (lower.Contains("recommend") || lower.Contains("which planview") || lower.Contains("fit") ||
            lower.Contains("cto") || lower.Contains("ceo") || lower.Contains("resource") ||
            lower.Contains("budget") || lower.Contains("financial") || lower.Contains("redo") ||
            lower.Contains("dashboard") || lower.Contains("visibility") || lower.Contains("lifecycle") ||
            lower.Contains("users"))
        {
            var userMatch = Regex.Match(lower, @"(\d{2,4})\s*(users|seats|people|employees)");
            var userCount = userMatch.Success && int.TryParse(userMatch.Groups[1].Value, out var parsedUsers)
                ? Math.Clamp(parsedUsers, 10, 5000)
                : (lower.Contains("small") || lower.Contains("starter") ? 25 : lower.Contains("mid") ? 80 : 160);

            var advisoryReq = new CustomerAdvisoryRequest
            {
                ConnectorTarget = "planview",
                CustomerName = "Customer Discovery Inquiry",
                CustomerType = lower.Contains("existing") ? "Existing Customer" : "New Customer",
                UserCount = userCount,
                NeedsExecutiveVisibility = lower.Contains("cto") || lower.Contains("ceo") || lower.Contains("executive") || lower.Contains("dashboard") || lower.Contains("visibility") || userCount >= 100,
                NeedsGlobalResourcePlanning = lower.Contains("resource") || lower.Contains("capacity") || lower.Contains("staffing") || userCount >= 50,
                NeedsProjectFinancialsAndRedos = lower.Contains("financial") || lower.Contains("budget") || lower.Contains("redo") || lower.Contains("capex") || userCount >= 50,
                NeedsToolIntegrations = lower.Contains("jira") || lower.Contains("salesforce") || lower.Contains("hub") || lower.Contains("sync") || lower.Contains("integrat"),
                NeedsAgileOrKanban = lower.Contains("agile") || lower.Contains("kanban") || lower.Contains("scrum"),
                NeedsAiAndAgenticAutomation = lower.Contains("ai") || lower.Contains("anvi") || lower.Contains("agent") || userCount >= 100,
                NeedsNvMspProvisioning = true,
                RequirementsText = question
            };

            var advice = _advisor.AdviseAsync(advisoryReq).GetAwaiter().GetResult();
            var points = new List<string>
            {
                $"Recommended Tier: {advice.RecommendedTierName} ({advice.EstimatedAnnualInvestment}) — Confidence {advice.ConfidencePercent}%.",
                $"Core Products: {string.Join(", ", advice.RecommendedProducts.Select(p => $"{p.Name} ({p.RoleInSolution})"))}.",
                $"Value Lifecycle Coverage: Planning -> Execution -> Resources -> Outcome ({string.Join(" | ", advice.LifecycleCoverage.Select(l => $"{l.Stage}: {l.MappedProducts}"))}).",
                $"NV Customer Fit Scorecard: {advice.FitScorecard.CompositeScore}/100 ({advice.FitScorecard.QualificationBand}) — Capability {advice.FitScorecard.CapabilityScore}, Attention {advice.FitScorecard.AttentionScore}, Focus {advice.FitScorecard.FocusScore}, NV AI Agent {advice.FitScorecard.NvAiAgentScore}.",
                $"Licensing Discovery: {advice.LicensingDiscoveryGuidance}"
            };

            return new ChatAskResponse
            {
                Headline = $"Recommended Solution: {advice.RecommendedTierName}",
                Answer = advice.ExecutiveSummary,
                KeyPoints = points,
                MatchedProducts = advice.RecommendedProducts.Select(p => p.Name).ToList(),
                RecommendedTier = advice.RecommendedTierName,
                Citations = hits,
                CanBuildSolution = true
            };
        }

        // 8. General / Open-Ended AMA Planview Question -> Synthesize directly from top KB hits
        var kbPoints = hits.Select(h =>
            $"{h.Title} ({h.Category}): {h.Snippet}" +
            (!string.IsNullOrWhiteSpace(h.LicensingModel) ? $" Licensing: {h.LicensingModel}" : "")
        ).ToList();

        if (lower.Contains("all product") || lower.Contains("what is planview") || lower.Contains("overview") || lower.Contains("catalog"))
        {
            kbPoints = products.Select(p =>
                $"{p.Name} ({p.Category} • Tiers {string.Join("/", p.RecommendedTiers)}): {p.Summary}"
            ).ToList();
            return new ChatAskResponse
            {
                Headline = $"Planview Complete Public Product Catalog ({products.Count} Products)",
                Answer = "Planview connects corporate strategy to execution across Planning -> Execution -> Resources -> Outcome. Here are all 9 indexed Planview products from our public Knowledge Base:",
                KeyPoints = kbPoints,
                MatchedProducts = products.Select(p => p.Name).ToList(),
                RecommendedTier = "Tier 1 Basic • Tier 2 Advanced • Tier 3 Enterprise",
                Citations = hits,
                CanBuildSolution = true
            };
        }

        return new ChatAskResponse
        {
            Headline = $"Planview Knowledge Base Answer ({hits.Count} Grounded Sources)",
            Answer = $"Based on our Planview Public Knowledge Base, here are the most relevant findings for \"{question}\":",
            KeyPoints = kbPoints,
            MatchedProducts = hits.Select(h => h.Title).Distinct().Take(4).ToList(),
            RecommendedTier = hits.FirstOrDefault()?.RecommendedTiers.Any() == true
                ? string.Join(" / ", hits.First().RecommendedTiers.Select(t => $"Tier {t}"))
                : "Planview Public KB",
            Citations = hits,
            CanBuildSolution = true
        };
    }

    private async Task<string?> TrySynthesizeWithFoundryAsync(string question, List<KbSearchHit> hits, CancellationToken ct)
    {
        try
        {
            var endpoint = _config["AzureFoundry:Endpoint"]!.TrimEnd('/');
            var apiKey = _config["AzureFoundry:ApiKey"]!;
            var deployment = _config["AzureFoundry:DeploymentName"] ?? "gpt-4.1";
            var apiVersion = _config["AzureFoundry:ApiVersion"] ?? "2024-10-21";

            var client = _httpClientFactory!.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(12);

            var url = $"{endpoint}/openai/deployments/{deployment}/chat/completions?api-version={apiVersion}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Add("api-key", apiKey);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            var context = string.Join("\n", hits.Select(h => $"- {h.Title}: {h.Snippet} (Licensing: {h.LicensingModel}; URL: {h.SourceUrl})"));
            var payload = new
            {
                temperature = 0.2,
                max_tokens = 260,
                messages = new object[]
                {
                    new { role = "system", content = "You are a concise Planview Solution Architect chatbot. Answer strictly from the provided Planview Public Knowledge Base context in 2-4 crisp sentences." },
                    new { role = "user", content = $"Question: {question}\n\nGrounded Planview KB Context:\n{context}" }
                }
            };

            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var res = await client.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
        }
        catch
        {
            return null;
        }
    }
}
