using EnterpriseMcpAdvisor.Models;
using EnterpriseMcpAdvisor.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EnterpriseMcpAdvisor.Tests;

public class AdvisorAndMcpTests
{
    private readonly KnowledgeBaseService _kb;
    private readonly AdvisoryEngineService _advisor;
    private readonly ConnectorOrchestratorService _connectors;
    private readonly PlanviewChatService _chat;
    private readonly DeliveryWorkflowService _workflow;
    private readonly PartnerLicenseAuditService _partnerAudit;
    private readonly McpServerService _mcp;

    public AdvisorAndMcpTests()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["McpServer:Name"] = "enterprise-mcp-agentic-advisor",
                ["McpServer:Version"] = "1.0.0",
                ["McpServer:ProtocolVersion"] = "2025-03-26"
            })
            .Build();

        _kb = new KnowledgeBaseService();
        _connectors = new ConnectorOrchestratorService();
        _advisor = new AdvisoryEngineService(_kb, config);
        _chat = new PlanviewChatService(_kb, _advisor, config);
        _workflow = new DeliveryWorkflowService(_kb, _advisor);
        _partnerAudit = new PartnerLicenseAuditService();
        _mcp = new McpServerService(_kb, _advisor, _connectors, _chat, _workflow, _partnerAudit, config);
    }

    [Fact]
    public void KnowledgeBase_LoadsAllPlanviewProductsTiersAndSources()
    {
        Assert.True(_kb.PlanviewKb.Products.Count >= 9);
        Assert.Equal(3, _kb.PlanviewKb.OfferingTiers.Count);
        Assert.Equal(4, _kb.PlanviewKb.Metadata.ValueLifecycle.Count);
        Assert.Equal(3, _kb.ConnectorsKb.Connectors.Count);
        Assert.NotEmpty(_kb.SearchIndexSchemaJson);
    }

    [Fact]
    public void KnowledgeBase_HybridSearch_ReturnsRelevantPlanviewProducts()
    {
        var hits = _kb.Search("CTO CEO portfolio dashboard global resource FLEX budgets", "planview", 5);
        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.ProductId == "pv-portfolios");
        Assert.All(hits, h => Assert.False(string.IsNullOrWhiteSpace(h.SourceUrl)));
    }

    [Fact]
    public async Task PlanviewAmaChatbot_AnswersAnyPlanviewQuestionWithCitations()
    {
        var tierAnswer = await _chat.AskAsync("Compare Planview Tier 1 Basic, Tier 2 Advanced, and Tier 3 Enterprise");
        Assert.Contains("3-Tier", tierAnswer.Headline);
        Assert.Equal(3, tierAnswer.KeyPoints.Count);
        Assert.NotEmpty(tierAnswer.Citations);

        var flexAnswer = await _chat.AskAsync("How does Planview Portfolios FLEX licensing and pricing discovery work?");
        Assert.Contains("Licensing", flexAnswer.Headline);
        Assert.Contains(flexAnswer.KeyPoints, p => p.Contains("FLEX"));
        Assert.NotEmpty(flexAnswer.Citations);

        var compAnswer = await _chat.AskAsync("What is the difference between AdaptiveWork and PPM Pro?");
        Assert.Contains("AdaptiveWork", compAnswer.Headline);
        Assert.Contains("PPM Pro", compAnswer.Headline);
        Assert.NotEmpty(compAnswer.Citations);

        var ctoAnswer = await _chat.AskAsync("We have 180 users and need CTO/CEO dashboards, global resources, and project budgets.");
        Assert.Contains("Tier 3", ctoAnswer.RecommendedTier ?? string.Empty);
        Assert.NotEmpty(ctoAnswer.Citations);
    }

    [Fact]
    public async Task PlanviewAmaChatbot_EstimatesAndRecommendsProductForTeamSizeAndBudgetIncludingTypos()
    {
        var typoPrompt = await _chat.AskAsync("i have 14 develoeprs i need to estimete and we have budget of 200 whathc prodcu ti use");
        Assert.Contains("14", typoPrompt.Headline);
        Assert.Contains(typoPrompt.MatchedProducts, p => p.Contains("AgilePlace"));
        Assert.Contains(typoPrompt.KeyPoints, k => k.Contains("Indicative Year-1 Total"));
        Assert.Contains(typoPrompt.KeyPoints, k => k.Contains("200"));
        Assert.NotEmpty(typoPrompt.Citations);

        var explicitBudget = await _chat.AskAsync("I have 14 developers, need an estimate, and have a budget of $200k — which Planview product should we use?");
        Assert.Contains("14 Developers", explicitBudget.Headline);
        Assert.Contains("$200K/year", explicitBudget.Headline);
        Assert.Contains(explicitBudget.MatchedProducts, p => p.Contains("AgilePlace"));
        Assert.NotEmpty(explicitBudget.Citations);

        var largeTeam = await _chat.AskAsync("We have 150 engineers and a $400k budget, which Planview product fits?");
        Assert.Contains("Tier 3", largeTeam.RecommendedTier ?? string.Empty);
        Assert.Contains(largeTeam.MatchedProducts, p => p.Contains("Portfolios"));
    }

    [Fact]
    public async Task DeliveryWorkflow_EnforcesBuildValidateApprovePublishGate()
    {
        var built = await _workflow.BuildSolutionAsync(new WorkflowBuildRequest
        {
            Prompt = "Enterprise Planview Tier 3 solution for CTO/CEO visibility and NV MSP",
            ClientAgent = "GitHub Copilot Agent",
            TargetType = "Azure VM Showcase"
        });
        Assert.Equal("Built", built.Status);
        Assert.NotEmpty(built.BlueprintArtifacts);

        // Publish must be blocked before validation and human approval
        Assert.Throws<InvalidOperationException>(() =>
            _workflow.ApproveAndPublish(built.RunId, new WorkflowApprovalRequest { ApproverName = "Architect" }));

        var validated = _workflow.ValidateRun(built.RunId);
        Assert.Equal("Validated", validated.Status);
        Assert.Equal(5, validated.ValidationChecks.Count);
        Assert.All(validated.ValidationChecks, c => Assert.True(c.Passed));

        var pending = _workflow.SubmitForApproval(built.RunId, "GitHub Copilot Agent");
        Assert.Equal("PendingApproval", pending.Status);

        var published = _workflow.ApproveAndPublish(built.RunId, new WorkflowApprovalRequest
        {
            ApproverName = "CTIO Reviewer",
            TargetType = "Azure VM Showcase",
            Note = "Approved for management demo."
        });
        Assert.Equal("ApprovedAndPublished", published.Status);
        Assert.NotNull(published.PublishedEndpointUrl);
        Assert.Contains("azure.com", published.PublishedEndpointUrl);

        // Verify product-specific prompt builds a tailored Tier 2 package matching mentioned products
        var tailored = await _workflow.BuildSolutionAsync(new WorkflowBuildRequest
        {
            Prompt = "What is the difference between AdaptiveWork and PPM Pro?",
            ClientAgent = "One-Page Planview AMA Chatbot",
            TargetType = "Azure VM Showcase"
        });
        Assert.Contains("Tier 2", tailored.RecommendedTier);
        Assert.Equal(2, tailored.RecommendedProducts.Count);
        Assert.Contains("Planview AdaptiveWork", tailored.RecommendedProducts);
        Assert.Contains("Planview PPM Pro", tailored.RecommendedProducts);
    }

    [Fact]
    public async Task Advisor_RecommendsTier3Enterprise_ForLargeExecutiveRequirement()
    {
        var result = await _advisor.AdviseAsync(new CustomerAdvisoryRequest
        {
            ConnectorTarget = "planview",
            CustomerName = "Global Corp",
            CustomerType = "New Customer",
            UserCount = 200,
            NeedsExecutiveVisibility = true,
            NeedsGlobalResourcePlanning = true,
            NeedsProjectFinancialsAndRedos = true,
            NeedsToolIntegrations = true,
            NeedsAiAndAgenticAutomation = true,
            NeedsNvMspProvisioning = true,
            RequirementsText = "CTO and CEO need portfolio visibility, global resources, budgets redos, and AI insights."
        });

        Assert.Equal(3, result.RecommendedTierNumber);
        Assert.Contains("Enterprise", result.RecommendedTierName);
        Assert.Contains(result.RecommendedProducts, p => p.ProductId == "pv-portfolios");
        Assert.Contains(result.RecommendedProducts, p => p.ProductId == "pv-anvi");
        Assert.True(result.FitScorecard.CompositeScore >= 80);
        Assert.Equal(4, result.LifecycleCoverage.Count);
    }

    [Fact]
    public async Task Advisor_RecommendsTier1Basic_ForSmallMilestoneTeam()
    {
        var result = await _advisor.AdviseAsync(new CustomerAdvisoryRequest
        {
            ConnectorTarget = "planview",
            CustomerName = "Starter Team",
            CustomerType = "New Customer",
            UserCount = 20,
            NeedsExecutiveVisibility = false,
            NeedsGlobalResourcePlanning = false,
            NeedsProjectFinancialsAndRedos = false,
            NeedsToolIntegrations = false,
            NeedsAiAndAgenticAutomation = false,
            NeedsNvMspProvisioning = false,
            RequirementsText = "Simple milestone Gantt project workspaces for a 20-person team."
        });

        Assert.Equal(1, result.RecommendedTierNumber);
        Assert.Contains("Basic", result.RecommendedTierName);
        Assert.Contains(result.RecommendedProducts, p => p.ProductId == "pv-projectplace");
    }

    [Fact]
    public async Task Advisor_SupportsSalesforceAndOutSystemsConnectors()
    {
        var sf = await _advisor.AdviseAsync(new CustomerAdvisoryRequest
        {
            ConnectorTarget = "salesforce",
            CustomerName = "Apex CRM",
            UserCount = 120,
            RequirementsText = "Automate Salesforce opportunity flows and Agentforce."
        });
        Assert.Equal("salesforce", sf.ConnectorId);
        Assert.NotEmpty(sf.RecommendedProducts);

        var os = await _advisor.AdviseAsync(new CustomerAdvisoryRequest
        {
            ConnectorTarget = "outsystems",
            CustomerName = "Digital Bank",
            UserCount = 90,
            RequirementsText = "Implement AI SDLC on OutSystems ODC with Mentor and Guardrails."
        });
        Assert.Equal("outsystems", os.ConnectorId);
        Assert.NotEmpty(os.RecommendedProducts);
    }

    [Fact]
    public async Task McpServer_HandlesInitializeToolsListToolsCallAndResourcesRead()
    {
        var init = await _mcp.HandleRequestAsync(new McpJsonRpcRequest { Id = 1, Method = "initialize" });
        Assert.Null(init.Error);
        Assert.NotNull(init.Result);

        var list = await _mcp.HandleRequestAsync(new McpJsonRpcRequest { Id = 2, Method = "tools/list" });
        Assert.Null(list.Error);
        Assert.Equal(17, _mcp.Tools.Count);

        var askCall = await _mcp.HandleRequestAsync(new McpJsonRpcRequest
        {
            Id = 3,
            Method = "tools/call",
            Params = new Dictionary<string, object?>
            {
                ["name"] = "planview_ask_kb",
                ["arguments"] = new Dictionary<string, object?>
                {
                    ["question"] = "What is Planview Portfolios?"
                }
            }
        });
        Assert.Null(askCall.Error);
        Assert.NotNull(askCall.Result);

        var res = await _mcp.HandleRequestAsync(new McpJsonRpcRequest
        {
            Id = 4,
            Method = "resources/read",
            Params = new Dictionary<string, object?> { ["uri"] = "kb://planview/catalog" }
        });
        Assert.Null(res.Error);
        Assert.NotEmpty(_mcp.GetTraces(10));
    }

    [Fact]
    public async Task PartnerLicenseAudit_ExecutesOAuthPkceFlowAndGeneratesBoughtVsUsedReport()
    {
        var tenants = _partnerAudit.ListTenants();
        Assert.Equal(3, tenants.Count);

        // Step 1: OAuth 2.0 + PKCE Redirect
        var session = _partnerAudit.InitiateOAuthPkce("my-fin-01", includeAnviMcp: true);
        Assert.Equal("AwaitingCustomerConsent", session.Status);
        Assert.Equal("S256", session.PkceMethod);
        Assert.Contains("planview.admin.users:read", session.RequestedReadOnlyScopes);
        Assert.Contains("planview.anvi.mcp:read", session.RequestedReadOnlyScopes);

        // Step 2: Approve & Issue Auto-Expiring Scoped Access Token
        var approved = _partnerAudit.ApproveOAuthAndIssueToken(session.SessionId, includeAnviMcp: true);
        Assert.Equal("TokenIssued", approved.Status);
        Assert.NotNull(approved.ScopedAccessTokenPreview);
        Assert.NotNull(approved.TokenExpiresAtUtc);

        // Step 3a/3b/3c & Step 4: Compare Bought vs. Used
        var report = _partnerAudit.RunHealthCheck(approved.TenantId, includeAnviMcp: true, approved.ScopedAccessTokenPreview);
        Assert.True(report.IsDemoDummyData);
        Assert.True(report.AnviMcpData.IncludedInRun);
        Assert.NotEmpty(report.ShelfwareModules);
        Assert.NotEmpty(report.OverLicensedUsers);
        Assert.NotEmpty(report.UpsellSignals);
        Assert.True(report.TotalRecoverableWasteUsd > 0);
        Assert.True(report.TotalUpsellOpportunityUsd > 0);
        Assert.Equal(6, report.ExecutionTrace.Count);

        // Optional Anvi disabled path & non-Anvi tenant
        var noAnviReport = _partnerAudit.RunHealthCheck("my-telco-02", includeAnviMcp: true);
        Assert.False(noAnviReport.AnviMcpData.IncludedInRun);
        Assert.Contains(noAnviReport.UpsellSignals, s => s.RecommendedProduct.Contains("Portfolios"));

        // Verify MCP tool exposure
        var mcpCall = await _mcp.HandleRequestAsync(new McpJsonRpcRequest
        {
            Id = 9,
            Method = "tools/call",
            Params = new Dictionary<string, object?>
            {
                ["name"] = "partner_run_license_health_check",
                ["arguments"] = new Dictionary<string, object?>
                {
                    ["tenantId"] = "my-energy-03",
                    ["includeAnviMcp"] = true
                }
            }
        });
        Assert.Null(mcpCall.Error);
        Assert.NotNull(mcpCall.Result);
    }
}
