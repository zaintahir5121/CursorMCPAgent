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

        // 0. Team-size + Budget / Estimation / "which product to use" advisory (handles typos like "develoeprs", "estimete", "whathc prodcu")
        var teamSizingResponse = TryBuildTeamBudgetEstimateAnswer(question, lower, hits);
        if (teamSizingResponse is not null)
        {
            return teamSizingResponse;
        }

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

    private ChatAskResponse? TryBuildTeamBudgetEstimateAnswer(string question, string lower, List<KbSearchHit> hits)
    {
        // Match team size even with casual spelling ("14 developers", "14 develoeprs", "14 devs", "team of 14", "50 engineers")
        var teamMatch = Regex.Match(lower, @"\b(\d{1,5})\s*(?:dev\w*|eng\w*|prog\w*|user\w*|seat\w*|member\w*|people|person\w*|employee\w*|pm\w*|staff)\b");
        if (!teamMatch.Success)
        {
            teamMatch = Regex.Match(lower, @"\bteam\s+(?:of|with)\s+(\d{1,5})\b");
        }

        // Match budget ("budget of 200", "budget $200k", "$200,000", "200k budget", "$200/month")
        var budgetMatch = Regex.Match(
            lower,
            @"(?:budget(?:\s+(?:of|is|around|under))?|spend|funding)\s*(?:of\s*)?\$?\s*(\d+(?:[.,]\d+)?)\s*(k|m|million|thousand)?(?:\s*(?:usd|dollars|\$|\/\s*mo(?:nth)?|per\s+month|monthly|\/\s*yr|\/\s*year|per\s+year|yearly|annual\w*))?",
            RegexOptions.IgnoreCase);

        if (!budgetMatch.Success)
        {
            budgetMatch = Regex.Match(
                lower,
                @"(?:\$\s*(\d+(?:[.,]\d+)?)\s*(k|m|million|thousand)?|\b(\d+(?:[.,]\d+)?)\s*(k|m)\b)(?:\s*(?:budget|\/\s*mo(?:nth)?|per\s+month|monthly|\/\s*yr|\/\s*year|per\s+year))?",
                RegexOptions.IgnoreCase);
        }

        var isEstimateOrPickIntent =
            lower.Contains("estimat") || lower.Contains("estimet") || lower.Contains("budget") || lower.Contains("budgt") ||
            lower.Contains("which product") || lower.Contains("what product") || lower.Contains("whathc") ||
            lower.Contains("prodcu") || lower.Contains("recommend") || lower.Contains("should i use") ||
            lower.Contains("should we use") || lower.Contains("how much") || lower.Contains("sizing") || lower.Contains("quote");

        var hasTeam = teamMatch.Success && int.TryParse(teamMatch.Groups[1].Value, out var rawTeamSize);
        var hasBudget = budgetMatch.Success;

        if (!hasTeam && !hasBudget)
        {
            return null;
        }

        if (!isEstimateOrPickIntent && !hasBudget)
        {
            return null;
        }

        var teamSize = hasTeam ? Math.Clamp(int.Parse(teamMatch.Groups[1].Value), 1, 10000) : 25;
        var isDevTeam = lower.Contains("dev") || lower.Contains("eng") || lower.Contains("agile") || lower.Contains("sprint") || lower.Contains("kanban") || lower.Contains("jira");
        var needsExecPortfolio = lower.Contains("cto") || lower.Contains("ceo") || lower.Contains("portfolio") || lower.Contains("executive");
        var needsFinancials = lower.Contains("financial") || lower.Contains("capex") || lower.Contains("redo") || lower.Contains("resource");

        // Parse budget value & unit (smartly detect bare numbers like "budget of 200")
        decimal? annualBudgetUsd = null;
        string? budgetDisplay = null;
        bool ambiguousSmallNumber = false;
        decimal rawBudgetNum = 0;

        if (hasBudget)
        {
            var numStr = !string.IsNullOrWhiteSpace(budgetMatch.Groups[1].Value)
                ? budgetMatch.Groups[1].Value
                : (budgetMatch.Groups.Count > 3 ? budgetMatch.Groups[3].Value : "");
            var unitStr = !string.IsNullOrWhiteSpace(budgetMatch.Groups[2].Value)
                ? budgetMatch.Groups[2].Value.ToLowerInvariant()
                : (budgetMatch.Groups.Count > 4 ? budgetMatch.Groups[4].Value.ToLowerInvariant() : "");
            var fullToken = budgetMatch.Value.ToLowerInvariant();
            var isMonthly = fullToken.Contains("/mo") || fullToken.Contains("per month") || fullToken.Contains("monthly");

            if (decimal.TryParse(numStr.Replace(",", ""), out rawBudgetNum) && rawBudgetNum > 0)
            {
                if (unitStr is "m" or "million")
                {
                    annualBudgetUsd = rawBudgetNum * 1_000_000m;
                    budgetDisplay = $"${rawBudgetNum:0.#}M/year";
                }
                else if (unitStr is "k" or "thousand")
                {
                    annualBudgetUsd = rawBudgetNum * 1_000m;
                    budgetDisplay = $"${rawBudgetNum:0.#}K/year";
                }
                else if (isMonthly)
                {
                    annualBudgetUsd = rawBudgetNum * 12m;
                    budgetDisplay = $"${rawBudgetNum:N0}/month (~${annualBudgetUsd:N0}/year)";
                }
                else if (rawBudgetNum >= 5000m)
                {
                    annualBudgetUsd = rawBudgetNum;
                    budgetDisplay = $"${rawBudgetNum:N0}/year";
                }
                else
                {
                    // Ambiguous shorthand like "budget of 200" (could mean $200K/yr enterprise budget OR $200/month)
                    ambiguousSmallNumber = true;
                    annualBudgetUsd = rawBudgetNum * 1_000m;
                    budgetDisplay = $"${rawBudgetNum:0.#}K/year (if you meant ${rawBudgetNum:N0}/month, see note below)";
                }
            }
        }

        // Determine best-fit Planview product mix and realistic ballpark estimate
        string tierLabel;
        List<string> recommendedProducts;
        string primaryPickSummary;
        string licenseEstimate;
        string onboardingEstimate;
        string totalYearOneEstimate;
        string budgetFitNote;

        var totalSeats = Math.Max(teamSize + Math.Max(2, (int)Math.Ceiling(teamSize * 0.15)), teamSize);

        if (teamSize >= 120 || needsExecPortfolio)
        {
            tierLabel = "Tier 3 — Enterprise";
            recommendedProducts = new List<string> { "Planview Portfolios", "Planview Viz", "Planview Hub", "Planview Anvi AI" };
            primaryPickSummary = $"For {teamSize} {(isDevTeam ? "developers" : "users")} with enterprise portfolio needs, **Planview Portfolios (FLEX)** + **Planview Hub** (+ **Planview Viz** / **Anvi AI**) is the right fit.";
            var lowLic = Math.Max(200, teamSize * 1200 / 1000);
            var highLic = Math.Max(450, teamSize * 2400 / 1000);
            licenseEstimate = $"Estimated Annual Subscription ({totalSeats} total seats across FLEX + Viewer roles): ~${lowLic}K – ${highLic}K/year (quote-based).";
            onboardingEstimate = "Implementation, Jira/ADO Hub sync & executive dashboard setup: ~$40K – $90K one-time (8–12 weeks).";
            totalYearOneEstimate = $"Indicative Year-1 Total: ~${lowLic + 40}K – ${highLic + 90}K.";
            budgetFitNote = annualBudgetUsd.HasValue
                ? (annualBudgetUsd.Value >= (lowLic + 40) * 1000m
                    ? $"Budget Fit ({budgetDisplay}): Comfortably covers Tier 3 Enterprise rollout."
                    : $"Budget Fit ({budgetDisplay}): Tight for full Tier 3 in Year 1 — start with Tier 2 (AdaptiveWork or PPM Pro + AgilePlace) and phase into Portfolios.")
                : "Planview enterprise pricing is quote-based; confirm exact FLEX vs Viewer counts in discovery.";
        }
        else if (teamSize <= 35)
        {
            var canAffordTier2 = !annualBudgetUsd.HasValue || annualBudgetUsd.Value >= 80_000m;
            if (isDevTeam)
            {
                tierLabel = canAffordTier2 && needsFinancials ? "Tier 2 — Advanced" : "Tier 1 — Basic (Agile Focus)";
                recommendedProducts = canAffordTier2
                    ? new List<string> { "Planview AgilePlace", "Planview ProjectPlace", "Planview Hub" }
                    : new List<string> { "Planview AgilePlace", "Planview ProjectPlace" };
                primaryPickSummary = $"For a team of {teamSize} developers, start with **Planview AgilePlace** (Kanban & agile flow boards for engineering) paired with **Planview ProjectPlace** (milestone & delivery tracking)" +
                                     (canAffordTier2 ? " — optionally adding **Planview Hub** to sync Jira/GitHub/Azure DevOps, or stepping up to **Planview AdaptiveWork** if you also need project financials and resource capacity." : ".");
            }
            else
            {
                tierLabel = needsFinancials && canAffordTier2 ? "Tier 2 — Advanced" : "Tier 1 — Basic";
                recommendedProducts = needsFinancials && canAffordTier2
                    ? new List<string> { "Planview AdaptiveWork", "Planview ProjectPlace" }
                    : new List<string> { "Planview ProjectPlace", "Planview AgilePlace" };
                primaryPickSummary = $"For a {teamSize}-person team, **Planview ProjectPlace** (workspaces, Gantt milestones & collaboration) is the fastest fit" +
                                     (needsFinancials && canAffordTier2 ? ", or **Planview AdaptiveWork** if you need budget tracking and resource capacity." : ".");
            }

            var lowLicK = Math.Max(15, (int)Math.Round(totalSeats * 1.0));
            var highLicK = Math.Max(35, (int)Math.Round(totalSeats * 2.2));
            var setupLowK = 8;
            var setupHighK = 20;
            var year1LowK = lowLicK + setupLowK;
            var year1HighK = highLicK + setupHighK;

            licenseEstimate = $"Estimated Annual Subscription ({teamSize} {(isDevTeam ? "developers" : "users")} + {totalSeats - teamSize} leads/PMs = ~{totalSeats} seats): ~${lowLicK}K – ${highLicK}K/year for Tier 1 (or ~$55K – $95K/year if upgrading to Tier 2 AdaptiveWork + Hub).";
            onboardingEstimate = $"Setup, Board Templates & Onboarding (3–5 weeks): ~${setupLowK}K – ${setupHighK}K one-time.";
            totalYearOneEstimate = $"Indicative Year-1 Total: ~${year1LowK}K – ${year1HighK}K (Tier 1) or ~$70K – $120K (Tier 2 with Hub sync).";

            if (annualBudgetUsd.HasValue)
            {
                if (ambiguousSmallNumber)
                {
                    budgetFitNote = $"Budget Fit (assuming ${rawBudgetNum:0.#}K/year): Your ~${rawBudgetNum:0.#}K budget easily covers Tier 1 (~${year1LowK}K–${year1HighK}K) or even Tier 2 AdaptiveWork + Planview Hub (~$70K–$120K), leaving healthy headroom. (Note: If '200' meant ${rawBudgetNum:N0}/month total / ~${rawBudgetNum * 12:N0}/year, Planview's enterprise subscriptions are custom-quoted and generally start higher — request a small-team Planview AgilePlace/ProjectPlace quote or consider lightweight entry tools first.)";
                }
                else if (annualBudgetUsd.Value < 12_000m)
                {
                    budgetFitNote = $"Budget Fit ({budgetDisplay}): Planview's enterprise subscriptions are quote-based and typically start around $15K+/year for small teams. At {budgetDisplay}, request a starter AgilePlace/ProjectPlace quote or start with a smaller core-seat pilot.";
                }
                else if (annualBudgetUsd.Value >= year1HighK * 1000m)
                {
                    budgetFitNote = $"Budget Fit ({budgetDisplay}): Comfortably within budget for {teamSize} {(isDevTeam ? "developers" : "users")} — covers licenses, onboarding, and optional Planview Hub (Jira/GitHub sync).";
                }
                else
                {
                    budgetFitNote = $"Budget Fit ({budgetDisplay}): Fits Tier 1 AgilePlace/ProjectPlace cleanly by keeping onboarding lean and phasing integrations to Year 2.";
                }
            }
            else
            {
                budgetFitNote = "Pricing Note: Planview does not publish fixed list prices; figures are indicative discovery ranges.";
            }
        }
        else
        {
            // Mid-size: 36 - 119 users
            tierLabel = "Tier 2 — Advanced";
            recommendedProducts = isDevTeam
                ? new List<string> { "Planview AdaptiveWork", "Planview AgilePlace", "Planview Hub" }
                : new List<string> { "Planview AdaptiveWork", "Planview PPM Pro", "Planview Hub" };
            primaryPickSummary = $"For {teamSize} {(isDevTeam ? "developers" : "users")}, **Planview AdaptiveWork** (or **PPM Pro**) paired with **Planview AgilePlace** & **Planview Hub** gives balanced delivery, resource capacity, and financial visibility.";
            var lowLicK = Math.Max(60, (int)Math.Round(totalSeats * 1.1));
            var highLicK = Math.Max(140, (int)Math.Round(totalSeats * 2.0));
            licenseEstimate = $"Estimated Annual Subscription (~{totalSeats} seats, role-tiered Full/Team/Viewer): ~${lowLicK}K – ${highLicK}K/year.";
            onboardingEstimate = "Implementation, Resource Setup & Jira/ADO Sync (6–8 weeks): ~$25K – $50K one-time.";
            totalYearOneEstimate = $"Indicative Year-1 Total: ~${lowLicK + 25}K – ${highLicK + 50}K.";
            budgetFitNote = annualBudgetUsd.HasValue
                ? (annualBudgetUsd.Value >= (lowLicK + 25) * 1000m
                    ? $"Budget Fit ({budgetDisplay}): Good fit for Tier 2 Advanced rollout."
                    : $"Budget Fit ({budgetDisplay}): Consider starting with Tier 1 AgilePlace/ProjectPlace for core seats first, then expanding to Tier 2.")
                : "Pricing Note: Exact subscription requires Planview role-tier discovery (Full vs Team vs Viewer).";
        }

        // Gather exact product citations matching the recommended products
        var matchedCitations = new List<KbSearchHit>();
        foreach (var rp in recommendedProducts)
        {
            var prod = _kb.PlanviewKb.Products.FirstOrDefault(p =>
                p.Name.Equals(rp, StringComparison.OrdinalIgnoreCase));
            if (prod is not null)
            {
                matchedCitations.Add(new KbSearchHit
                {
                    ChunkId = $"chk-{prod.Id}-overview",
                    ConnectorId = "planview",
                    ProductId = prod.Id,
                    Title = prod.Name,
                    Category = prod.Category,
                    Snippet = prod.Summary,
                    LicensingModel = prod.LicensingModel,
                    RecommendedTiers = prod.RecommendedTiers,
                    LifecycleStages = prod.LifecycleStages,
                    Score = 0.95,
                    SourceUrl = prod.SourceUrl
                });
            }
        }
        if (matchedCitations.Count == 0)
        {
            matchedCitations = hits.Take(3).ToList();
        }

        var budgetHeadlinePart = hasBudget
            ? (ambiguousSmallNumber ? $" • ${rawBudgetNum:0.#}K Budget" : $" • {budgetDisplay}")
            : "";

        return new ChatAskResponse
        {
            Headline = $"Recommendation for {teamSize} {(isDevTeam ? "Developers" : "Users")}{budgetHeadlinePart}",
            Answer = primaryPickSummary.Replace("**", ""),
            KeyPoints = new List<string>
            {
                $"Best-Fit Products ({tierLabel}): {string.Join(", ", recommendedProducts)}.",
                licenseEstimate,
                onboardingEstimate,
                totalYearOneEstimate,
                budgetFitNote
            },
            MatchedProducts = recommendedProducts,
            RecommendedTier = tierLabel,
            Citations = matchedCitations,
            CanBuildSolution = false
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
