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
        _mcp = new McpServerService(_kb, _advisor, _connectors, config);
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
        Assert.Equal(10, _mcp.Tools.Count);

        var call = await _mcp.HandleRequestAsync(new McpJsonRpcRequest
        {
            Id = 3,
            Method = "tools/call",
            Params = new Dictionary<string, object?>
            {
                ["name"] = "planview_provision_msp_user",
                ["arguments"] = new Dictionary<string, object?>
                {
                    ["customerName"] = "Northstar Energy",
                    ["userEmail"] = "cto@northstar.com",
                    ["role"] = "Portfolio Management FLEX User"
                }
            }
        });
        Assert.Null(call.Error);
        Assert.NotNull(call.Result);

        var res = await _mcp.HandleRequestAsync(new McpJsonRpcRequest
        {
            Id = 4,
            Method = "resources/read",
            Params = new Dictionary<string, object?> { ["uri"] = "kb://planview/catalog" }
        });
        Assert.Null(res.Error);
        Assert.NotEmpty(_mcp.GetTraces(10));
    }
}
