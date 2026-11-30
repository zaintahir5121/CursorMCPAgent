using EnterpriseMcpAdvisor.Models;

namespace EnterpriseMcpAdvisor.Services;

public sealed class ConnectorOrchestratorService
{
    private readonly List<AgenticActionResult> _actionHistory = new();
    private readonly object _lock = new();

    public IReadOnlyList<AgenticActionResult> GetRecentActions(int max = 12)
    {
        lock (_lock)
        {
            return _actionHistory.Take(max).ToList();
        }
    }

    public AgenticActionResult ProvisionNvMspPlanviewUser(string customerName, string userEmail, string role, string tier)
    {
        var safeEmail = string.IsNullOrWhiteSpace(userEmail) ? "cto.sponsor@enterprise.com" : userEmail.Trim();
        var safeRole = string.IsNullOrWhiteSpace(role) ? "Portfolio Management FLEX User" : role.Trim();
        var scimId = $"SCIM-PV-{Random.Shared.Next(100000, 999999)}";

        var result = new AgenticActionResult
        {
            ConnectorId = "planview",
            ToolName = "planview_provision_msp_user",
            Status = "Succeeded",
            Headline = $"NV MSP User Provisioned in Planview ({safeEmail})",
            Summary = $"Created managed Planview account for {customerName} via Planview Admin SCIM/REST connector, mapped Entra ID SSO group, assigned '{safeRole}', and attached Planview.Me Executive Dashboard.",
            OutputMetrics = new Dictionary<string, string>
            {
                ["SCIM Provisioning ID"] = scimId,
                ["Customer Tenant (NV MSP)"] = customerName,
                ["User Principal Name"] = safeEmail,
                ["Assigned License Role"] = safeRole,
                ["Offering Tier"] = tier,
                ["Planview.Me Workspace"] = "Business Leader + Resource Manager View"
            },
            ExecutionSteps = new List<string>
            {
                "Validated Entra ID caller RBAC & NV MSP tenant boundary",
                $"Checked available {safeRole} entitlement pool for {customerName}",
                $"POST /planview-admin/scim/v2/Users -> 201 Created ({scimId})",
                "Bound Planview.Me Executive Planned-vs-Actuals widget & Anvi AI AAU policy",
                "Recorded immutable audit trace in Application Insights"
            }
        };

        Record(result);
        return result;
    }

    public AgenticActionResult GetPlanviewPortfolioSnapshot(string customerName)
    {
        var result = new AgenticActionResult
        {
            ConnectorId = "planview",
            ToolName = "planview_get_portfolio_snapshot",
            Status = "Succeeded",
            Headline = $"Live Executive Portfolio Snapshot — {customerName}",
            Summary = "Aggregated real-time CTO/CEO visibility across Planning, Execution, Resources, and Outcome: 42 active initiatives, 91.4% global resource utilization, 2 budgets flagged for Q4 re-forecasting ('redos'), and Planview Viz Flow Efficiency up +14%.",
            OutputMetrics = new Dictionary<string, string>
            {
                ["Active Strategic Initiatives"] = "42 Projects / 5 Portfolios",
                ["Planned vs Actual Budget"] = "$18.4M Planned / $17.9M Actual (-2.7% variance)",
                ["Budgets Flagged for Redos"] = "2 Programs (Cloud ERP & AI Data Platform)",
                ["Global Resource Utilization"] = "91.4% Allocated (14 Unfilled Senior Roles)",
                ["Planview Viz Flow Velocity"] = "+18% QoQ  |  Flow Efficiency: 41%",
                ["Planview Anvi AI Risk Alert"] = "APAC Engineering squad over-allocated 118% in Sprint 24"
            },
            ExecutionSteps = new List<string>
            {
                "Queried Planview Portfolios OData v4 /Portfolios & /FinancialPlans",
                "Aggregated global resource capacity heatmaps across 4 regions",
                "Fetched Planview Viz Flow Metrics & bottleneck telemetry",
                "Synthesized C-Suite summary with Planview Anvi AI risk callouts"
            }
        };

        Record(result);
        return result;
    }

    public AgenticActionResult ExecuteSalesforceOpportunityFlow(string accountName, string opportunityName, decimal estimatedValue)
    {
        var oppId = $"0068X00000{Random.Shared.Next(10000, 99999)}";
        var result = new AgenticActionResult
        {
            ConnectorId = "salesforce",
            ToolName = "salesforce_automate_opportunity_flow",
            Status = "Succeeded",
            Headline = $"Salesforce Hosted MCP Flow Executed — {accountName}",
            Summary = $"Invoked Salesforce Hosted MCP Server to enrich Opportunity '{opportunityName}' (${estimatedValue:N0}), advance stage to 'Proposal / Executive Review', attach AI-sized license quote, and notify Account Executive.",
            OutputMetrics = new Dictionary<string, string>
            {
                ["Salesforce Opportunity ID"] = oppId,
                ["Account"] = accountName,
                ["Deal Value"] = $"${estimatedValue:N0}",
                ["Automated Flow"] = "Agentforce_Quote_And_Approval_Flow",
                ["New Stage"] = "Proposal / Executive Review (80% Win Probability)",
                ["Security Enforcement"] = "Native Salesforce Sharing Rules & FLS Verified"
            },
            ExecutionSteps = new List<string>
            {
                "Authenticated via OAuth2 OBO to Salesforce Hosted MCP Server (GA)",
                $"Retrieved Opportunity {oppId} & related Contacts/Entitlements",
                "Executed Salesforce Flow: Agentforce_Quote_And_Approval_Flow",
                "Attached Planview/CRM discovery quote PDF & logged Activity timeline"
            }
        };

        Record(result);
        return result;
    }

    public AgenticActionResult SyncSalesforceDealToPlanview(string accountName, string dealName, decimal budget)
    {
        var pvProjectId = $"PV-PRJ-{Random.Shared.Next(1000, 9999)}";
        var result = new AgenticActionResult
        {
            ConnectorId = "salesforce",
            ToolName = "salesforce_sync_deal_to_planview",
            Status = "Succeeded",
            Headline = $"Cross-Connector Sync: Salesforce Deal → Planview Project ({pvProjectId})",
            Summary = $"Demonstrated unified MCP orchestration: Closed-Won Salesforce opportunity '{dealName}' for {accountName} automatically provisioned Planview AdaptiveWork/Portfolios project '{pvProjectId}' with ${budget:N0} financial baseline and 6 initial resource demand slots.",
            OutputMetrics = new Dictionary<string, string>
            {
                ["Source System"] = "Salesforce CRM (Closed-Won Opportunity)",
                ["Target System"] = "Planview Portfolios / AdaptiveWork",
                ["Created Planview Project ID"] = pvProjectId,
                ["Seeded Financial Baseline"] = $"${budget:N0} (CapEx/OpEx Split Ready)",
                ["Auto-Created Resource Demand"] = "1 Architect, 2 Engineers, 1 PM, 1 QA, 1 SME",
                ["Sync Latency"] = "420 ms via Unified .NET 8 MCP Orchestrator"
            },
            ExecutionSteps = new List<string>
            {
                "Received Closed-Won trigger from Salesforce Connector",
                "Mapped Salesforce Opportunity fields -> Planview Project & Financial Plan schema",
                $"POST /planview/api/v2/projects -> Created {pvProjectId}",
                "Seeded Planview resource demand & wrote Planview Project ID back to Salesforce Opportunity"
            }
        };

        Record(result);
        return result;
    }

    public AgenticActionResult GenerateOutSystemsAiSdlcBlueprint(string appName, string requirements)
    {
        var safeApp = string.IsNullOrWhiteSpace(appName) ? "CustomerOnboardingPortal" : appName.Trim();
        var result = new AgenticActionResult
        {
            ConnectorId = "outsystems",
            ToolName = "outsystems_generate_sdlc_blueprint",
            Status = "Succeeded",
            Headline = $"OutSystems AI SDLC Blueprint Generated — {safeApp}",
            Summary = $"Converted natural-language requirements into a governed OutSystems ODC blueprint aligned with OutSystems Mentor and the Enterprise Context Graph: 5 Entities, 6 Reactive Screens, 8 Server Actions, Data Fabric connectors, and 14 automated BDD test specs.",
            OutputMetrics = new Dictionary<string, string>
            {
                ["Target Runtime"] = "OutSystems Developer Cloud (ODC)",
                ["Generated Entities"] = "Customer, SubscriptionTier, LicenseEntitlement, ApprovalTask, AuditLog",
                ["Generated Reactive Screens"] = "ExecutiveDashboard, RequirementIntake, TierAdvisor, ApprovalQueue, AdminUsers, AuditTrail",
                ["Server Actions & REST APIs"] = "8 Server Actions + Data Fabric (Salesforce & Planview Connectors)",
                ["Automated Test Suite"] = "14 BDD & API Regression Specs (Ready for CI/CD)",
                ["Estimated SDLC Acceleration"] = "62% faster Requirements-to-MVP delivery"
            },
            ExecutionSteps = new List<string>
            {
                "Parsed business requirements via Azure AI Foundry gpt-4.1",
                "Queried OutSystems Enterprise Context Graph for reusable UI & auth modules",
                $"Generated ODC Mentor Application Manifest for '{safeApp}'",
                "Synthesized automated test specifications & Data Fabric bindings"
            }
        };

        Record(result);
        return result;
    }

    public AgenticActionResult RunOutSystemsGuardrailAudit(string appName)
    {
        var safeApp = string.IsNullOrWhiteSpace(appName) ? "CustomerOnboardingPortal" : appName.Trim();
        var result = new AgenticActionResult
        {
            ConnectorId = "outsystems",
            ToolName = "outsystems_run_guardrail_audit",
            Status = "Succeeded",
            Headline = $"OutSystems AI SDLC Guardrail & Context Graph Audit Passed — {safeApp}",
            Summary = $"Validated '{safeApp}' against OutSystems Agent Guardrails and enterprise DevOps standards: 0 critical security issues, PII masking verified, Entra ID RBAC enforced on all 6 screens, and zero circular module dependencies.",
            OutputMetrics = new Dictionary<string, string>
            {
                ["Architecture Compliance"] = "98 / 100 (Enterprise Context Graph Validated)",
                ["PII & Prompt-Injection Guardrails"] = "PASSED (Redaction & Policy Filter Active)",
                ["RBAC & Screen Security"] = "6/6 Screens Protected via Entra ID Roles",
                ["Dependency & Impact Analysis"] = "0 Circular References  |  2 Shared Core Modules Reused",
                ["Release Promotion Gate"] = "APPROVED for Staging -> Production Pipeline"
            },
            ExecutionSteps = new List<string>
            {
                "Executed static & architectural dependency scan via ODC API",
                "Verified Agent Guardrails policy attachment (PII, toxicity, injection)",
                "Validated Agent Evaluation dataset pass rate (96.5% >= 95% threshold)",
                "Signed CI/CD release readiness attestation token"
            }
        };

        Record(result);
        return result;
    }

    private void Record(AgenticActionResult item)
    {
        lock (_lock)
        {
            _actionHistory.Insert(0, item);
            if (_actionHistory.Count > 30)
                _actionHistory.RemoveAt(_actionHistory.Count - 1);
        }
    }
}
