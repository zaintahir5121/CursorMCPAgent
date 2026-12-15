using Xunit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Infrastructure.DependencyInjection;

namespace SalesBasic.Tests;

public class CoordinatorFlowTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var configPath = Path.Combine(tempRoot, "appsettings.json");
        File.WriteAllText(configPath, $$"""
        {
          "SalesBasic": {
            "DataPath": "{{dataPath.Replace("\\", "\\\\")}}",
            "SessionStorePath": "{{Path.Combine(tempRoot, "sessions").Replace("\\", "\\\\")}}",
            "CrmStorePath": "{{Path.Combine(tempRoot, "crm").Replace("\\", "\\\\")}}",
            "AnalyticsPath": "{{Path.Combine(tempRoot, "analytics").Replace("\\", "\\\\")}}",
            "UploadsPath": "{{Path.Combine(tempRoot, "uploads").Replace("\\", "\\\\")}}",
            "LocalVectorPath": "{{Path.Combine(tempRoot, "vectors").Replace("\\", "\\\\")}}",
            "ConnectionsPath": "{{Path.Combine(tempRoot, "connections").Replace("\\", "\\\\")}}",
            "IntegrationSettingsPath": "{{Path.Combine(tempRoot, "integration-settings.json").Replace("\\", "\\\\")}}",
            "AllowDemoIntegrations": true
          }
        }
        """);

        var config = new ConfigurationBuilder()
            .AddJsonFile(configPath, optional: false)
            .Build();

        services.AddLogging(b => b.AddDebug());
        services.AddSingleton<IConfiguration>(config);
        services.AddSalesBasicInfrastructure(config);
        services.AddSalesBasicAgents();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task End_to_end_discovery_to_handoff_creates_crm_records()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();

        var start = await coordinator.StartAsync();
        Assert.False(string.IsNullOrWhiteSpace(start.SessionId));

        var interest = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Both Salesforce & Planview"
        });
        Assert.Equal(VendorFocus.Both, interest.Prospect.Interest);

        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "HelixOps"
        });

        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Integrating Salesforce with Planview after opportunity close"
        });

        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "elena.vogt@helixops.example"
        });

        var rec = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Recommend a package"
        });
        Assert.NotNull(rec.Recommendation);

        // Qualified ICP prefers meeting booking; force live handoff path.
        var handoff = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Talk to sales instead"
        });

        Assert.False(string.IsNullOrWhiteSpace(handoff.CrmLeadId));
        Assert.Contains("Salesforce", handoff.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Knowledge_search_returns_salesforce_hits()
    {
        await using var sp = BuildProvider();
        var knowledge = sp.GetRequiredService<IKnowledgeSearch>();
        var hits = await knowledge.SearchAsync("What is Agentforce Sales?", "salesforce");
        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.Title.Contains("Agentforce", StringComparison.OrdinalIgnoreCase));
    }
}
