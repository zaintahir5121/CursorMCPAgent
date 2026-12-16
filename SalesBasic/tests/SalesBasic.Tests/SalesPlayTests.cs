using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using SalesBasic.Infrastructure.DependencyInjection;
using Xunit;

namespace SalesBasic.Tests;

public class SalesPlayTests
{
    [Fact]
    public void Buying_group_fills_the_deal_room()
    {
        var session = new ConversationSession
        {
            Prospect = new ProspectProfile { Company = "Northstar", Email = "jordan@northstar.example" }
        };
        var message = "Our champion is Priya Shah. The economic buyer is Sam Okonkwo. The metric is cycle time. We decide by June. Competing with Smartsheet.";
        Assert.True(SalesPlayAdvisor.Capture(session, message));

        var play = SalesPlayAdvisor.Read(session);
        Assert.Equal(5, play.Ready);
        Assert.Contains(play.Gaps, g => g.Done && g.Label.Contains("Priya Shah", StringComparison.Ordinal));
        Assert.Contains(play.Gaps, g => g.Done && g.Label.Contains("Sam Okonkwo", StringComparison.Ordinal));
        Assert.Equal("June", session.Prospect.Timeline);
        var reply = SalesPlayAdvisor.Format(play, "buying");
        Assert.Contains("Priya Shah", reply, StringComparison.Ordinal);
        Assert.Contains("5/5", reply, StringComparison.Ordinal);
    }

    [Fact]
    public void Low_seat_use_recommends_the_planview_edition_they_already_own()
    {
        var skus = new List<CatalogueSku>
        {
            new() { Id = "pv-adaptivework-pro", Name = "Planview AdaptiveWork Professional", Vendor = "Planview" },
            new() { Id = "pv-hub-sf-integration", Name = "Planview Hub ↔ Salesforce Integration", Vendor = "Planview" },
            new() { Id = "sf-agentforce-starter", Name = "Agentforce Sales Starter Pack", Vendor = "Salesforce" }
        };
        var pick = SalesPlayAdvisor.Choose(skus, new UsageFootprint
        {
            Provider = "Planview",
            Bought = ["AdaptiveWork Professional 54/80"],
            Used = ["AdaptiveWork Professional activeUsers 49"],
            Utilization = 54d / 80d
        }, new ProspectProfile { Interest = VendorFocus.Planview });

        Assert.Equal("pv-adaptivework-pro", pick.Sku?.Id);
        Assert.Contains("will work", pick.Why, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("assigned", pick.Why, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_live_hub_recommends_agentforce_on_the_salesforce_side()
    {
        var skus = new List<CatalogueSku>
        {
            new() { Id = "sf-agentforce-starter", Name = "Agentforce Sales Starter Pack", Vendor = "Salesforce" },
            new() { Id = "pv-adaptivework-pro", Name = "Planview AdaptiveWork Professional", Vendor = "Planview" }
        };
        var pick = SalesPlayAdvisor.Choose(skus, new UsageFootprint
        {
            Bought = ["AdaptiveWork Enterprise 198/250"],
            Utilization = 0.81,
            HasSalesforceConnector = true
        }, new ProspectProfile { Interest = VendorFocus.Both });

        Assert.Equal("sf-agentforce-starter", pick.Sku?.Id);
        Assert.Contains("Hub", pick.Why, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_builds_the_buying_group_close_plan_and_usage_lead()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.NotNull(start.Play);
        Assert.Equal(0, start.Play!.Ready);

        var room = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "We are Northwind, casey@northwind.example. Our champion is Priya Shah. The economic buyer is Sam Okonkwo. The metric is cycle time. We decide by June. Competing with Smartsheet."
        });
        Assert.Equal("play", room.Agent);
        Assert.Equal(5, room.Play?.Ready);
        Assert.Contains("Priya Shah", room.Reply, StringComparison.Ordinal);

        var plan = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Build the mutual close plan"
        });
        Assert.Contains("Mutual close plan", plan.Reply, StringComparison.Ordinal);
        Assert.Contains("Sam Okonkwo", plan.Reply, StringComparison.Ordinal);

        var usage = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Recommend from what they bought and what they use",
            CompanyDomainHint = "northwind.example"
        });
        Assert.Equal("play", usage.Agent);
        Assert.Contains("AdaptiveWork", usage.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("will work", usage.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("54/80", usage.Reply, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(usage.CrmLeadId));
        Assert.Equal("Planview AdaptiveWork Professional", usage.Play?.PackageTitle);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-play-tests", Guid.NewGuid().ToString("N"));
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
        var config = new ConfigurationBuilder().AddJsonFile(configPath).Build();
        services.AddLogging(b => b.AddDebug());
        services.AddSingleton<IConfiguration>(config);
        services.AddSalesBasicInfrastructure(config);
        services.AddSalesBasicAgents();
        return services.BuildServiceProvider();
    }
}
