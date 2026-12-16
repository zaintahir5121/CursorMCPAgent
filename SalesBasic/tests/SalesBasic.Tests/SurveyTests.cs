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
    public void Weave_adds_a_survey_fact_the_answer_missed()
    {
        var woven = CustomerSurvey.Weave(
            "Agentforce helps sellers prepare for meetings.",
            "What hurts most right now: Pipeline and forecasting");
        Assert.Contains("Pipeline and forecasting", woven);
    }

    [Fact]
    public void Weave_stays_quiet_when_the_answer_already_uses_the_fact()
    {
        var woven = CustomerSurvey.Weave(
            "Agentforce sits on Salesforce.",
            "What are you looking at: Salesforce");
        Assert.DoesNotContain("I'll keep in mind", woven);
    }

    [Fact]
    public async Task A_new_customer_can_answer_and_a_seller_can_edit()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var store = sp.GetRequiredService<ISurveyStore>();
        var start = await coordinator.StartAsync();
        Assert.NotNull(start.Survey);
        Assert.Contains(start.Survey!.Questions, q => q.Id == "focus");
        Assert.False(start.Survey.Editing);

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
        Assert.Contains(added.Survey!.Questions, q => q.Prompt.Contains("region", StringComparison.OrdinalIgnoreCase));

        var saved = await store.GetAsync();
        Assert.Contains(saved.Questions, q => q.Prompt.Contains("region", StringComparison.OrdinalIgnoreCase));

        var answered = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "survey:pain:Pipeline and forecasting"
        });
        Assert.Equal("Pipeline and forecasting", answered.Survey?.Questions.First(q => q.Id == "pain").Answer);
        Assert.Contains("What are you looking at?", answered.Reply);

        var ask = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is Agentforce?"
        });
        Assert.Equal("knowledge", ask.Agent);
        Assert.Contains("Pipeline and forecasting", ask.Reply);

        var focus = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "survey:focus:Salesforce"
        });
        Assert.Equal(VendorFocus.Salesforce, focus.Prospect.Interest);
    }

    [Fact]
    public async Task Skip_hides_the_survey_card()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var skipped = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "skip survey"
        });
        Assert.Null(skipped.Survey);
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
