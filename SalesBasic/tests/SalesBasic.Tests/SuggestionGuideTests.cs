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

public class SuggestionGuideTests
{
    [Fact]
    public void Welcome_suggests_questions_and_not_a_side_menu()
    {
        var chips = SuggestionGuide.Welcome();
        Assert.Contains("What is Agentforce?", chips);
        Assert.DoesNotContain(chips, c => c.Contains("Connect", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(chips, c => c.Contains("Next best", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void An_agentforce_question_suggests_the_next_question()
    {
        var chips = SuggestionGuide.After("What is Agentforce?", null, new ConversationSession());
        Assert.Contains("More details", chips);
        Assert.Contains(chips, c => c.Contains("priced", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(chips, c => c.Contains("buying group", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_named_company_adds_the_open_deal_question()
    {
        var session = new ConversationSession
        {
            Prospect = new ProspectProfile { Company = "Northwind", Email = "casey@northwind.example" }
        };
        var chips = SuggestionGuide.After("What is Agentforce?", null, session);
        Assert.Contains("Who is the champion on this deal?", chips);
    }

    [Fact]
    public async Task Chat_welcome_has_no_side_moves_and_follows_the_question()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.Contains("What is Agentforce?", start.QuickReplies);
        Assert.DoesNotContain(start.Reply, "Pick a move", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(start.QuickReplies, q => q.Contains("Connect", StringComparison.OrdinalIgnoreCase));

        var answer = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is Agentforce?"
        });
        Assert.Equal("knowledge", answer.Agent);
        Assert.Contains(answer.QuickReplies, q => q.Contains("priced", StringComparison.OrdinalIgnoreCase) || q.Contains("More details", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(answer.QuickReplies, q => q.Equals("Pipeline risk", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_company_sentence_keeps_the_name_not_the_whole_message()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.Equal("This conversation", start.Deal?.Deal);

        var answer = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Northwind wants Agentforce"
        });
        Assert.Equal("Northwind", answer.Deal?.Deal);
        Assert.Contains("Who is the champion on this deal?", answer.QuickReplies);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-suggest-tests", Guid.NewGuid().ToString("N"));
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
