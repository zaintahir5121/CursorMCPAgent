using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using EnterpriseMcpAdvisor.Models;

namespace EnterpriseMcpAdvisor.Services;

public sealed class AdvisoryEngineService
{
    private readonly KnowledgeBaseService _kb;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory? _httpClientFactory;

    public bool IsLiveAzureFoundryConfigured =>
        !string.IsNullOrWhiteSpace(_config["AzureFoundry:Endpoint"]) &&
        !string.IsNullOrWhiteSpace(_config["AzureFoundry:ApiKey"]);

    public AdvisoryEngineService(
        KnowledgeBaseService kb,
        IConfiguration config,
        IHttpClientFactory? httpClientFactory = null)
    {
        _kb = kb;
        _config = config;
        _httpClientFactory = httpClientFactory;
    }

    public async Task<AdvisoryRecommendationResult> AdviseAsync(CustomerAdvisoryRequest request, CancellationToken ct = default)
    {
        var connector = (request.ConnectorTarget ?? "planview").Trim().ToLowerInvariant();
        var result = connector switch
        {
            "salesforce" => BuildSalesforceAdvice(request),
            "outsystems" => BuildOutSystemsAdvice(request),
            _ => BuildPlanviewAdvice(request)
        };

        if (IsLiveAzureFoundryConfigured && _httpClientFactory is not null)
        {
            var enriched = await TryEnrichSummaryWithAzureFoundryAsync(request, result, ct);
            if (!string.IsNullOrWhiteSpace(enriched))
            {
                result.ExecutiveSummary = enriched;
                result.ExecutionEngine = $"Live Microsoft Azure AI Foundry ({_config["AzureFoundry:DeploymentName"] ?? "gpt-4.1"}) + Grounded KB";
            }
        }

        return result;
    }

    private AdvisoryRecommendationResult BuildPlanviewAdvice(CustomerAdvisoryRequest req)
    {
        var text = $"{req.RequirementsText} {req.ExistingTools}".ToLowerInvariant();
        var wantsPsa = text.Contains("professional services") || text.Contains("billing") || text.Contains("margin") || text.Contains("psa") || text.Contains("clarizen");
        var wantsItPmo = text.Contains("it pmo") || text.Contains("innotas") || text.Contains("intake") || text.Contains("timesheet");
        var wantsKanban = req.NeedsAgileOrKanban || text.Contains("kanban") || text.Contains("agile") || text.Contains("scrum") || text.Contains("safe");
        var wantsGantt = text.Contains("gantt") || text.Contains("milestone") || text.Contains("simple project");
        var wantsViz = text.Contains("viz") || text.Contains("flow metric") || text.Contains("value stream") || text.Contains("engineering") || text.Contains("roi");
        var wantsHub = req.NeedsToolIntegrations || text.Contains("jira") || text.Contains("azure devops") || text.Contains("servicenow") || text.Contains("salesforce") || text.Contains("sync");
        var wantsAnvi = req.NeedsAiAndAgenticAutomation || text.Contains("ai") || text.Contains("anvi") || text.Contains("agent") || text.Contains("copilot");

        // Determine Offering Tier (Tier 1 Basic | Tier 2 Advanced | Tier 3 Enterprise)
        var complexityPoints = 0;
        if (req.UserCount >= 100) complexityPoints += 3;
        else if (req.UserCount >= 45) complexityPoints += 2;
        else complexityPoints += 1;

        if (req.NeedsExecutiveVisibility || text.Contains("ceo") || text.Contains("cto") || text.Contains("cfo") || text.Contains("okr") || text.Contains("scenario"))
            complexityPoints += 2;
        if (req.NeedsGlobalResourcePlanning || text.Contains("global resource") || text.Contains("capacity"))
            complexityPoints += 2;
        if (req.NeedsProjectFinancialsAndRedos || text.Contains("budget") || text.Contains("financial") || text.Contains("redo") || text.Contains("capex"))
            complexityPoints += 2;
        if (wantsHub) complexityPoints += 1;
        if (wantsViz) complexityPoints += 2;
        if (wantsAnvi) complexityPoints += 1;

        var tierNumber = complexityPoints >= 9 || req.UserCount >= 120
            ? 3
            : complexityPoints >= 5 || req.UserCount >= 45
                ? 2
                : 1;

        var tierObj = _kb.PlanviewKb.OfferingTiers.First(t => t.TierNumber == tierNumber);
        var productsById = _kb.PlanviewKb.Products.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var selected = new List<RecommendedProductItem>();

        void AddProduct(string id, string role, string rationale)
        {
            if (productsById.TryGetValue(id, out var p) && selected.All(s => s.ProductId != id))
            {
                selected.Add(new RecommendedProductItem
                {
                    ProductId = p.Id,
                    Name = p.Name,
                    RoleInSolution = role,
                    LicensingUnit = p.LicensingModel,
                    FitRationale = rationale,
                    SourceUrl = p.SourceUrl
                });
            }
        }

        if (tierNumber == 3)
        {
            AddProduct("pv-portfolios", "Core Enterprise SPM Platform",
                "Delivers CTO/CEO strategic portfolio visibility, what-if scenario modeling, global resource capacity, and CapEx/OpEx budgets & re-forecasting (redos). FLEX users also unlock ProjectPlace & AgilePlace.");
            AddProduct("pv-planviewme", "Executive & Resource Manager Workspace",
                "Provides standalone Business Leader & Resource Manager dashboards for Planned-vs-Actuals budgets, OKR health, and staffing approvals.");
            if (wantsHub)
                AddProduct("pv-hub", "Value Stream Integration Backbone",
                    $"Eliminates duplicate entry by synchronizing {req.ExistingTools} near-real-time into executive portfolios.");
            if (wantsViz || req.NeedsExecutiveVisibility)
                AddProduct("pv-viz", "AI Value Stream & Flow Analytics",
                    "Measures delivery flow velocity, predicts bottlenecks, and proves digital transformation ROI for CTO/CIO leadership.");
            if (wantsAnvi)
                AddProduct("pv-anvi", "Embedded Generative AI & Scheduled Agents",
                    "Adds natural-language Planview Anvi Chat & scheduled risk agents (shared annual AAUs) alongside our MCP NV AI Agent.");
            if (wantsPsa)
                AddProduct("pv-adaptivework", "PSA & Delivery Automation Extension",
                    "Connects client billing, engagement margins, and configurable delivery workflows into the enterprise portfolio.");
        }
        else if (tierNumber == 2)
        {
            if (wantsPsa)
            {
                AddProduct("pv-adaptivework", "Core PPM & Professional Services Platform",
                    "Ideal for configurable workflows, resource utilization, client/internal financials, margins, and project re-forecasting.");
            }
            else if (wantsItPmo || req.UserCount <= 80)
            {
                AddProduct("pv-ppmpro", "Core IT PMO & Resource Governance Platform",
                    "Purpose-built IT PMO solution for project intake scoring, global staffing calendars, timesheets, and multi-currency budgets.");
            }
            else
            {
                AddProduct("pv-portfolios", "Standard Portfolio Planning Package (Up to 100 FLEX)",
                    "Provides strategic prioritization, scenario modeling, and global resource capacity with FLEX access to ProjectPlace & AgilePlace.");
            }

            AddProduct("pv-planviewme", "Executive & Resource Dashboards",
                "Unifies Planned-vs-Actuals financials and resource capacity approvals for leadership visibility.");
            if (wantsHub)
                AddProduct("pv-hub", "Delivery Toolchain Integration",
                    $"Synchronizes {req.ExistingTools} into Planview to keep delivery status and financials accurate.");
            if (wantsKanban)
                AddProduct("pv-agileplace", "Enterprise Kanban Execution Layer",
                    "Visualizes continuous Agile/Kanban workflows and cross-team dependencies.");
            if (wantsAnvi)
                AddProduct("pv-anvi", "Conversational AI Add-On (AAUs)",
                    "Enables Anvi AI chat over portfolio & third-party data with annual shared AAU pool.");
        }
        else
        {
            if (wantsKanban && !wantsGantt)
            {
                AddProduct("pv-agileplace", "Core Lean/Agile Kanban Platform",
                    "Visual Kanban boards, continuous workflow management, blocker tracking, and Lean delivery metrics.");
                AddProduct("pv-projectplace", "Complementary Milestone Workspaces",
                    "Adds Gantt charts and collaborative document workspaces for traditional projects.");
            }
            else
            {
                AddProduct("pv-projectplace", "Core Collaborative Project Management",
                    "All-inclusive per-user workspace combining Gantt milestone schedules, Kanban task boards, and document sharing.");
                if (wantsKanban)
                    AddProduct("pv-agileplace", "Agile & Kanban Flow Extension",
                        "Supports teams running continuous Scrum/Kanban delivery.");
            }
        }

        // Customer Fit Scorecard (Capability, Attention, Focus, NV AI Agent)
        var fit = BuildPlanviewFitScorecard(req, tierNumber, wantsHub, wantsAnvi);

        // Planview Value Lifecycle Coverage: Planning -> Execution -> Resources -> Outcome
        var lifecycle = new List<LifecycleStageMapping>
        {
            new()
            {
                Stage = "Planning",
                IsCovered = true,
                MappedProducts = string.Join(", ", selected.Where(s => s.ProductId is "pv-portfolios" or "pv-adaptivework" or "pv-ppmpro" or "pv-projectplace").Select(s => s.Name).DefaultIfEmpty("Planview Portfolios")),
                BusinessOutcome = "Aligns work plans, property/portfolio investments, OKRs, and annual budgets before execution begins."
            },
            new()
            {
                Stage = "Execution",
                IsCovered = true,
                MappedProducts = string.Join(", ", selected.Where(s => s.ProductId is "pv-projectplace" or "pv-agileplace" or "pv-adaptivework" or "pv-hub").Select(s => s.Name).DefaultIfEmpty("ProjectPlace / AgilePlace (via FLEX)")),
                BusinessOutcome = "Connects milestone, hybrid, and Agile delivery teams with near-real-time status roll-up."
            },
            new()
            {
                Stage = "Resources",
                IsCovered = tierNumber >= 2 || req.NeedsGlobalResourcePlanning,
                MappedProducts = tierNumber >= 2
                    ? string.Join(", ", selected.Where(s => s.ProductId is "pv-portfolios" or "pv-adaptivework" or "pv-ppmpro" or "pv-planviewme").Select(s => s.Name).DefaultIfEmpty("Planview Portfolios"))
                    : "Upgrade to Tier 2 (PPM Pro / AdaptiveWork) for full global capacity",
                BusinessOutcome = "Delivers global resource visibility, demand-vs-capacity staffing, project financials, and budget re-forecasting (redos)."
            },
            new()
            {
                Stage = "Outcome",
                IsCovered = true,
                MappedProducts = string.Join(", ", selected.Where(s => s.ProductId is "pv-planviewme" or "pv-viz" or "pv-anvi" or "pv-portfolios").Select(s => s.Name).DefaultIfEmpty("Project Dashboards")),
                BusinessOutcome = "Gives CTO, CEO, and Business Leaders live portfolio dashboards, Flow ROI metrics, and AI-guided decisions."
            }
        };

        var searchQuery = $"{req.RequirementsText} {req.ExistingTools} {tierObj.Name} {(req.NeedsExecutiveVisibility ? "cto ceo dashboard" : "")} {(req.NeedsProjectFinancialsAndRedos ? "project financials budgets redos" : "")} {(req.NeedsGlobalResourcePlanning ? "global resource capacity" : "")}";
        var citations = _kb.Search(searchQuery, "planview", topK: 5);

        // Role licensing estimation summary
        var flexCount = Math.Max(10, (int)Math.Round(req.UserCount * 0.35));
        var adminCount = Math.Max(2, (int)Math.Ceiling(req.UserCount / 50.0));
        var viewerCount = Math.Max(5, req.UserCount - flexCount - adminCount);

        var licensingGuidance = tierNumber switch
        {
            3 => $"Recommended Custom Enterprise Licensing Discovery: ~{flexCount} Portfolio FLEX Users (unlocking ProjectPlace & AgilePlace), {adminCount} Administrator FLEX Users, ~{viewerCount} Executive Viewers/Time-Capture seats, Planview Hub integration flow bundle ({req.ExistingTools}), Planview Viz value stream tier, and an annual shared Planview Anvi AI Units (AAU) pool.",
            2 => $"Recommended Role-Based Licensing Discovery: ~{flexCount} Full Users (or Portfolios Standard up to 100 FLEX), {adminCount} Admins, ~{viewerCount} Team Members/Viewers, plus Planview Hub bidirectional connector flows for {req.ExistingTools}.",
            _ => $"Recommended Simple Per-User Discovery: {req.UserCount} all-inclusive per-user seats on ProjectPlace (100% functionality single plan) and/or role-based AgilePlace seats—fast onboarding with clean expansion path to Tier 2."
        };

        var customerIntro = req.CustomerType.Contains("Existing", StringComparison.OrdinalIgnoreCase)
            ? $"For existing Planview customer {req.CustomerName} ({req.UserCount} users), our advisor recommends an expansion roadmap into {tierObj.Name}"
            : $"For prospective customer {req.CustomerName} ({req.UserCount} users), our advisor recommends launching on {tierObj.Name}";

        return new AdvisoryRecommendationResult
        {
            ConnectorId = "planview",
            CustomerName = req.CustomerName,
            CustomerType = req.CustomerType,
            RecommendedTierNumber = tierNumber,
            RecommendedTierName = tierObj.Name,
            TierTagline = tierObj.Tagline,
            ConfidencePercent = Math.Min(98, 84 + Math.Min(14, selected.Count * 2 + citations.Count)),
            ExecutiveSummary = $"{customerIntro} ({tierObj.Tagline}). By combining {string.Join(", ", selected.Select(p => p.Name))}, leadership achieves end-to-end Planning → Execution → Resources → Outcome governance with an NV Customer Fit Score of {fit.CompositeScore}/100 ({fit.QualificationBand}).",
            RecommendedProducts = selected,
            LicensingDiscoveryGuidance = licensingGuidance,
            EstimatedAnnualInvestment = tierObj.EstimatedAnnualInvestmentRange,
            NvMspProvisioningPlan = req.NeedsNvMspProvisioning
                ? $"NV MSP Automated Onboarding Ready: Provision {req.UserCount} users via Planview Admin SCIM/REST API ({adminCount} Admins, {flexCount} Full/FLEX, {viewerCount} Viewers) with Entra ID SSO and pre-configured Planview.Me CTO/CEO dashboards."
                : tierObj.NvMspSupport,
            FitScorecard = fit,
            LifecycleCoverage = lifecycle,
            DiscoveryQuestions = new List<string>
            {
                $"Confirm exact user role split across your {req.UserCount} users (Portfolio FLEX/Full vs Team Members vs Executive Viewers vs Time-Capture).",
                $"Which delivery systems ({req.ExistingTools}) require near-real-time synchronization via Planview Hub?",
                "How frequently do executives perform budget re-forecasting ('redos') and what-if capacity scenarios?",
                "Will NV MSP manage multi-tenant user provisioning and Planview Anvi AAU consumption governance?"
            },
            GroundedCitations = citations,
            AgenticUpgradeActions = new List<string>
            {
                "planview_provision_msp_user — Auto-create tenant users & FLEX/Admin roles via NV MSP",
                "planview_get_portfolio_snapshot — Pull live CTO/CEO portfolio budgets (redos) & global resource capacity",
                "salesforce_sync_deal_to_planview — Auto-spin up Planview workspace when Salesforce deal closes-won"
            }
        };
    }

    private static CustomerFitScorecard BuildPlanviewFitScorecard(CustomerAdvisoryRequest req, int tierNumber, bool wantsHub, bool wantsAnvi)
    {
        var capability = Math.Clamp(52 + (req.UserCount >= 100 ? 22 : req.UserCount >= 45 ? 14 : 6) + (wantsHub ? 12 : 0) + (req.NeedsProjectFinancialsAndRedos ? 10 : 0), 45, 98);
        var attention = Math.Clamp(50 + (req.NeedsExecutiveVisibility ? 30 : 8) + (tierNumber == 3 ? 14 : tierNumber == 2 ? 8 : 2), 45, 98);
        var focus = Math.Clamp(54 + (req.NeedsGlobalResourcePlanning ? 16 : 4) + (req.NeedsProjectFinancialsAndRedos ? 16 : 4) + (!string.IsNullOrWhiteSpace(req.RequirementsText) ? 10 : 0), 48, 97);
        var nvAiAgent = Math.Clamp(52 + (wantsAnvi ? 24 : 5) + (req.NeedsNvMspProvisioning ? 18 : 4), 45, 99);

        return new CustomerFitScorecard
        {
            CapabilityScore = capability,
            CapabilityReason = $"Scale of {req.UserCount} users with {(wantsHub ? "multi-tool integration" : "focused delivery")} maturity fits Tier {tierNumber}.",
            AttentionScore = attention,
            AttentionReason = req.NeedsExecutiveVisibility
                ? "High CTO/CEO dashboard sponsorship drives rapid executive adoption."
                : "Departmental sponsorship; executive dashboard showcase recommended.",
            FocusScore = focus,
            FocusReason = "Clear alignment on Planning → Execution → Resources → Outcome and financial/resource governance.",
            NvAiAgentScore = nvAiAgent,
            NvAiAgentReason = req.NeedsNvMspProvisioning
                ? "Strong readiness for Planview Anvi AI, MCP Agentic APIs, and NV MSP automated user creation."
                : "Advisory-first entry with smooth Phase 2 API automation expansion."
        };
    }

    private AdvisoryRecommendationResult BuildSalesforceAdvice(CustomerAdvisoryRequest req)
    {
        var tierNumber = req.UserCount >= 100 || req.NeedsAiAndAgenticAutomation ? 3 : req.UserCount >= 40 ? 2 : 1;
        var tierName = tierNumber switch
        {
            3 => "Tier 3 — Enterprise (Agentforce + Hosted MCP Federation)",
            2 => "Tier 2 — Advanced (Enterprise CRM + Flow Automation)",
            _ => "Tier 1 — Basic (Core Sales & Service Cloud)"
        };

        var citations = _kb.Search($"{req.RequirementsText} salesforce agentforce mcp flow", "salesforce", topK: 4);
        var fit = new CustomerFitScorecard
        {
            CapabilityScore = Math.Min(96, 68 + (req.UserCount >= 50 ? 20 : 10)),
            CapabilityReason = $"CRM footprint ({req.UserCount} users) ready for Flow, Apex, and Hosted MCP integration.",
            AttentionScore = req.NeedsExecutiveVisibility ? 92 : 76,
            AttentionReason = "CRO/CTIO visibility into pipeline velocity, win rates, and automated SLA adherence.",
            FocusScore = 88,
            FocusReason = "Clear focus on shifting from manual CRM entry to autonomous Opportunity & Case workflows.",
            NvAiAgentScore = req.NeedsAiAndAgenticAutomation ? 95 : 74,
            NvAiAgentReason = "Salesforce Hosted MCP Servers (GA) federate directly behind our .NET 8 MCP Front-Door."
        };

        return new AdvisoryRecommendationResult
        {
            ConnectorId = "salesforce",
            CustomerName = req.CustomerName,
            CustomerType = req.CustomerType,
            RecommendedTierNumber = tierNumber,
            RecommendedTierName = tierName,
            TierTagline = "CRM Solution Advisory & Autonomous Workflow Automation via Hosted MCP",
            ConfidencePercent = 94,
            ExecutiveSummary = $"For {req.CustomerName}, our Unified MCP Front-Door recommends {tierName}. Connecting Microsoft Azure AI Foundry directly to Salesforce Hosted MCP Servers preserves native Salesforce sharing rules and field-level security while automating Opportunity qualification, quote preparation, Case resolution, and Closed-Won Deal → Planview project provisioning.",
            RecommendedProducts = new List<RecommendedProductItem>
            {
                new()
                {
                    ProductId = "sf-agentforce",
                    Name = "Salesforce Agentforce + Hosted MCP Server",
                    RoleInSolution = "Autonomous CRM Execution",
                    LicensingUnit = "Enterprise / Agentforce Edition + Flex Credits",
                    FitRationale = "Exposes org data, Salesforce Flows, and Apex actions securely to our unified .NET 8 MCP Front-Door.",
                    SourceUrl = "https://www.outsystems.com/ai/ai-agent-development-platforms"
                },
                new()
                {
                    ProductId = "sf-flow",
                    Name = "Salesforce Flow & MuleSoft Integration",
                    RoleInSolution = "Workflow & Cross-System Bridge",
                    LicensingUnit = "Included Flow Automation + Connector Entitlements",
                    FitRationale = "Triggers automated Planview project creation and resource demand when enterprise deals close-won.",
                    SourceUrl = "https://www.outsystems.com/ai/ai-agent-development-platforms"
                }
            },
            LicensingDiscoveryGuidance = $"Discovery scope: {req.UserCount} CRM seats across Sales/Service Cloud, Agentforce Flex Credit volume, and cross-connector webhook/MCP sync with Planview.",
            EstimatedAnnualInvestment = tierNumber == 3 ? "$180K – $650K / year" : "$55K – $165K / year",
            NvMspProvisioningPlan = "NV MSP Managed Salesforce + Planview Bridge: Entra ID SSO federation, OAuth Connected App governance, and Flow guardrail monitoring.",
            FitScorecard = fit,
            LifecycleCoverage = new List<LifecycleStageMapping>
            {
                new() { Stage = "Planning", IsCovered = true, MappedProducts = "Sales Cloud Pipeline & Forecasting", BusinessOutcome = "AI-assisted territory, quota, and deal-scoring intelligence." },
                new() { Stage = "Execution", IsCovered = true, MappedProducts = "Salesforce Flows & Agentforce", BusinessOutcome = "Autonomous lead triage, quote generation, and case resolution." },
                new() { Stage = "Resources", IsCovered = true, MappedProducts = "Deal -> Planview MCP Bridge", BusinessOutcome = "Auto-reserves delivery resources in Planview upon Closed-Won." },
                new() { Stage = "Outcome", IsCovered = true, MappedProducts = "Executive Revenue & Margin Dashboards", BusinessOutcome = "Connects CRM revenue directly to project delivery profitability." }
            },
            DiscoveryQuestions = new List<string>
            {
                "Which Salesforce Clouds (Sales, Service, Data Cloud) and Edition are currently licensed?",
                "Which top 3 repetitive CRM workflows (Opportunity updates, Quote prep, Case triage) should become autonomous first?",
                "Should Closed-Won Opportunities automatically trigger Planview AdaptiveWork/Portfolios project creation?"
            },
            GroundedCitations = citations,
            AgenticUpgradeActions = new List<string>
            {
                "salesforce_automate_opportunity_flow — Execute automated Opportunity scoring & quote routing",
                "salesforce_sync_deal_to_planview — Create Planview project & resource request from Closed-Won deal"
            }
        };
    }

    private AdvisoryRecommendationResult BuildOutSystemsAdvice(CustomerAdvisoryRequest req)
    {
        var tierNumber = req.UserCount >= 80 || req.NeedsAiAndAgenticAutomation ? 3 : req.UserCount >= 30 ? 2 : 1;
        var tierName = tierNumber switch
        {
            3 => "Tier 3 — Enterprise (Agentic Systems Platform + AI SDLC)",
            2 => "Tier 2 — Advanced (ODC Standard + Mentor in IDE + Data Fabric)",
            _ => "Tier 1 — Basic (ODC Foundation + Mentor App Generator)"
        };

        var citations = _kb.Search($"{req.RequirementsText} outsystems mentor ai sdlc agent workbench", "outsystems", topK: 4);
        var fit = new CustomerFitScorecard
        {
            CapabilityScore = 91,
            CapabilityReason = "Custom .NET 8 MCP Adapter bridges OutSystems ODC REST APIs with Enterprise Context Graph.",
            AttentionScore = req.NeedsExecutiveVisibility ? 90 : 78,
            AttentionReason = "CTIO mandate to accelerate software delivery via governed AI SDLC.",
            FocusScore = 93,
            FocusReason = "End-to-end SDLC focus: Requirements -> Data Model -> Screens -> Tests -> Guardrails -> CI/CD.",
            NvAiAgentScore = 96,
            NvAiAgentReason = "Combines Azure AI Foundry reasoning with OutSystems Mentor, Agent Workbench & Agent Guardrails."
        };

        return new AdvisoryRecommendationResult
        {
            ConnectorId = "outsystems",
            CustomerName = req.CustomerName,
            CustomerType = req.CustomerType,
            RecommendedTierNumber = tierNumber,
            RecommendedTierName = tierName,
            TierTagline = "AI-Driven Software Development Lifecycle (AI SDLC) via Unified MCP Bridge",
            ConfidencePercent = 95,
            ExecutiveSummary = $"For {req.CustomerName}, our Unified MCP Front-Door recommends {tierName}. Because OutSystems currently lacks an official first-party MCP server, our custom .NET 8 MCP Adapter provides a governed, enterprise-hardened bridge to OutSystems ODC APIs, OutSystems Mentor patterns, Enterprise Context Graph architecture validation, and Agent Guardrails.",
            RecommendedProducts = new List<RecommendedProductItem>
            {
                new()
                {
                    ProductId = "os-mentor",
                    Name = "OutSystems ODC + OutSystems Mentor",
                    RoleInSolution = "AI SDLC Generation & IDE Copilot",
                    LicensingUnit = "Application Units (AUs) + ODC Enterprise Tier",
                    FitRationale = "Converts natural-language requirements into full-stack data entities, reactive UI screens, and server actions.",
                    SourceUrl = "https://www.outsystems.com/ai/best-ai-development-platforms"
                },
                new()
                {
                    ProductId = "os-workbench",
                    Name = "Agent Workbench, Context Graph & Guardrails",
                    RoleInSolution = "Governance, Security & Eval Layer",
                    LicensingUnit = "OutSystems Agentic Systems Entitlement",
                    FitRationale = "Enforces PII filtering, prompt-injection defense, architectural dependency checks, and pre-prod evaluations.",
                    SourceUrl = "https://www.outsystems.com/ai/ai-agent-development-platforms"
                }
            },
            LicensingDiscoveryGuidance = $"Discovery scope: Application Units (AUs), target developer/factory squads ({req.UserCount} stakeholders), O11-to-ODC migration scope, and Data Fabric external connectors.",
            EstimatedAnnualInvestment = tierNumber == 3 ? "$150K – $500K / year" : "$60K – $145K / year",
            NvMspProvisioningPlan = "NV MSP AI SDLC Factory: Automated developer RBAC onboarding, CI/CD guardrail gates, and Azure AI Foundry evaluation pipelines.",
            FitScorecard = fit,
            LifecycleCoverage = new List<LifecycleStageMapping>
            {
                new() { Stage = "Planning", IsCovered = true, MappedProducts = "MCP Requirement-to-Spec Generator", BusinessOutcome = "Translates business epics into structured OutSystems functional & data specs." },
                new() { Stage = "Execution", IsCovered = true, MappedProducts = "OutSystems Mentor & ODC Studio", BusinessOutcome = "Accelerates entity, screen, server action, and unit-test generation." },
                new() { Stage = "Resources", IsCovered = true, MappedProducts = "Enterprise Context Graph & Data Fabric", BusinessOutcome = "Reuses governed components and cross-system data without duplication." },
                new() { Stage = "Outcome", IsCovered = true, MappedProducts = "Agent Guardrails & DevOps Release Gate", BusinessOutcome = "Ships compliant, audited enterprise apps 3x faster with zero shadow AI." }
            },
            DiscoveryQuestions = new List<string>
            {
                "Are your teams currently running OutSystems 11 (O11) or OutSystems Developer Cloud (ODC)?",
                "Which SDLC stages (Requirements, Data Modeling, Testing, Architecture Review) cause the biggest bottlenecks?",
                "What security, PII, and regulatory compliance guardrails must run before production deployment?"
            },
            GroundedCitations = citations,
            AgenticUpgradeActions = new List<string>
            {
                "outsystems_generate_sdlc_blueprint — Auto-generate Entities, Screens, Server Actions & Test Cases",
                "outsystems_run_guardrail_audit — Run Context Graph, PII & Security compliance pre-flight check"
            }
        };
    }

    private async Task<string?> TryEnrichSummaryWithAzureFoundryAsync(
        CustomerAdvisoryRequest req,
        AdvisoryRecommendationResult draft,
        CancellationToken ct)
    {
        try
        {
            var endpoint = _config["AzureFoundry:Endpoint"]!.TrimEnd('/');
            var deployment = _config["AzureFoundry:DeploymentName"] ?? "gpt-4.1";
            var apiKey = _config["AzureFoundry:ApiKey"]!;
            var apiVersion = _config["AzureFoundry:ApiVersion"] ?? "2024-10-21";

            var url = $"{endpoint}/openai/deployments/{deployment}/chat/completions?api-version={apiVersion}";
            var client = _httpClientFactory!.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);

            var payload = new
            {
                messages = new object[]
                {
                    new { role = "system", content = "You are an Enterprise Solution Architect specializing in Planview, Salesforce, OutSystems, and Microsoft Azure AI Foundry. Write a crisp 3-sentence executive summary grounded strictly in the provided recommendation data." },
                    new { role = "user", content = $"Customer: {req.CustomerName} ({req.CustomerType}, {req.UserCount} users). Connector: {req.ConnectorTarget}. Tier: {draft.RecommendedTierName}. Products: {string.Join(", ", draft.RecommendedProducts.Select(p => p.Name))}. Fit Score: {draft.FitScorecard.CompositeScore}/100. Requirements: {req.RequirementsText}" }
                },
                temperature = 0.2,
                max_tokens = 220
            };

            using var httpReq = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            httpReq.Headers.Add("api-key", apiKey);
            httpReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var resp = await client.SendAsync(httpReq, ct);
            if (!resp.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();
        }
        catch
        {
            return null;
        }
    }
}
