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

public class DealDeskTests
{
    [Fact]
    public void Next_action_asks_for_a_date_when_the_deal_has_no_timeline()
    {
        var session = new ConversationSession
        {
            Prospect = new ProspectProfile
            {
                Company = "Globex Corp",
                Email = "jordan@globex.example",
                Interest = VendorFocus.Both,
                FitScore = 80,
                Qualification = QualificationStatus.Qualified
            }
        };

        var read = DealSignalAdvisor.Read(session);
        Assert.Contains("date", read.NextAction, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("rising", read.Momentum);
        var reply = DealSignalAdvisor.Format(read, "next");
        Assert.Contains("next best action", reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Globex", reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Closed_lost_deal_is_high_risk_and_coaches_the_reopen()
    {
        var session = new ConversationSession
        {
            Prospect = new ProspectProfile
            {
                Company = "HelixOps",
                Email = "alex@helixops.example",
                IsExistingCustomer = true,
                FitScore = 40,
                Qualification = QualificationStatus.Gathering
            }
        };
        session.Metadata["sf-lost-names"] = "Data Cloud pilot 2024";
        session.Metadata["sf-deals"] = "Agentforce expansion";

        var read = DealSignalAdvisor.Read(session);
        Assert.Equal("high", read.Risk);
        Assert.Equal("Agentforce expansion", read.Deal);
        Assert.Contains("closed-lost", read.Coaching, StringComparison.OrdinalIgnoreCase);
        var reply = DealSignalAdvisor.Format(read, "risk");
        Assert.Contains("Risk", reply);
        Assert.Contains("momentum", reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_handles_next_action_coaching_follow_up_and_risk()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.NotNull(start.Deal);

        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "We are Globex Corp, email jordan@globex.example. We need Salesforce and Planview."
        });

        var next = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is the next best action on this deal?"
        });
        Assert.Equal("deal", next.Agent);
        Assert.Contains("next best action", next.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Globex", next.Reply, StringComparison.OrdinalIgnoreCase);

        var coach = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Coach me like a top seller"
        });
        Assert.Contains("top seller", coach.Reply, StringComparison.OrdinalIgnoreCase);

        var follow = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Draft a follow-up and update the CRM"
        });
        Assert.Contains("Follow-up", follow.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Lead", follow.Reply);
        Assert.False(string.IsNullOrWhiteSpace(follow.CrmLeadId));

        var risk = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Show pipeline risk and momentum"
        });
        Assert.Contains("risk", risk.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("momentum", risk.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(risk.Deal);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-deal-tests", Guid.NewGuid().ToString("N"));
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
