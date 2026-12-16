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

public class SurveyTests
{
    [Fact]
    public void Different_questions_match_different_surveys()
    {
        Assert.Null(CustomerSurvey.Match("What is Agentforce?"));
        Assert.Null(CustomerSurvey.Match("How does AdaptiveWork handle resources?"));
        Assert.Null(CustomerSurvey.Match("How does Planview work with Salesforce?"));
        Assert.Equal(CustomerSurvey.Buying, CustomerSurvey.Match("What should we buy for a new team?"));
        Assert.Equal(CustomerSurvey.Planview, CustomerSurvey.Match("Help us choose Planview for our team"));
        Assert.Equal(CustomerSurvey.Together, CustomerSurvey.Match("Help us choose Salesforce and Planview for our team"));
        Assert.Null(CustomerSurvey.Match("Book a meeting"));
    }

    [Fact]
    public void Weave_adds_a_survey_fact_the_answer_missed()
    {
        var woven = CustomerSurvey.Weave(
            "Agentforce helps sellers prepare for meetings.",
            "Salesforce — What should Salesforce improve: Forecasting");
        Assert.Contains("Forecasting", woven);
    }

    [Fact]
    public async Task Welcome_has_no_survey_and_a_question_opens_one_step()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.Null(start.Survey);

        var salesforce = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is Agentforce?"
        });
        Assert.Null(salesforce.Survey);
        Assert.InRange(salesforce.Reply.Length, 1, 200);
        Assert.Empty(salesforce.ConnectActions);

        var meeting = await coordinator.StartAsync();
        var booked = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = meeting.SessionId,
            Message = "Book a meeting"
        });
        Assert.Null(booked.Survey);
    }

    [Fact]
    public async Task Carousel_advances_then_finishes_and_feeds_the_next_answer()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var store = sp.GetRequiredService<ISurveyStore>();
        var start = await coordinator.StartAsync();
        var opened = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What should we buy?"
        });
        Assert.Equal(CustomerSurvey.Buying, opened.Survey?.Id);
        var first = opened.Survey!.Current!;

        var next = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = $"survey-next:buying:{first.Id}:Salesforce"
        });
        Assert.Equal(1, next.Survey?.Step);
        Assert.False(string.IsNullOrWhiteSpace(next.Reply));
        Assert.DoesNotContain("Step", next.Reply, StringComparison.OrdinalIgnoreCase);

        var denied = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "add question: Which region? | Americas | Europe"
        });
        Assert.Contains("Sign in", denied.Reply);

        var added = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            CanEditSurvey = true,
            Message = "add question: Which region? | Americas | Europe"
        });
        Assert.True(added.Survey?.Editing);
        var saved = await store.GetAsync(CustomerSurvey.Buying);
        Assert.Contains(saved.Questions, q => q.Prompt.Contains("region", StringComparison.OrdinalIgnoreCase));

        var record = await store.GetResponseAsync(start.SessionId);
        Assert.Equal("Salesforce", record.Sheet(CustomerSurvey.Buying)["product"]);

        var planview = await coordinator.StartAsync();
        var pv = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = planview.SessionId,
            Message = "Help us choose Planview for our team"
        });
        Assert.Equal(CustomerSurvey.Planview, pv.Survey?.Id);
        Assert.Contains("?", pv.Reply);
    }

    [Fact]
    public async Task Skip_hides_the_carousel()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is Agentforce?"
        });
        var skipped = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "skip survey"
        });
        Assert.Null(skipped.Survey);

        var again = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Tell me more about Agentforce?"
        });
        Assert.Null(again.Survey);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-survey-tests", Guid.NewGuid().ToString("N"));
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
