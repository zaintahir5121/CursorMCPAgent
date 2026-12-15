using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Infrastructure.DependencyInjection;
using Xunit;

namespace SalesBasic.Tests;

public class PiperSdrFlowTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-piper-tests", Guid.NewGuid().ToString("N"));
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

    [Fact]
    public async Task Vip_target_account_gets_abm_greeting_and_can_book_meeting()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();

        await coordinator.HandleAsync(new ChatRequest { SessionId = start.SessionId, Message = "Both Salesforce & Planview" });
        var vip = await coordinator.HandleAsync(new ChatRequest { SessionId = start.SessionId, Message = "HelixOps" });
        Assert.True(vip.VipAlert || vip.Prospect.IsVipTargetAccount);

        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Integrating Salesforce with Planview",
        });
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "elena.vogt@helixops.example"
        });

        var offer = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Book a meeting"
        });
        Assert.NotEmpty(offer.MeetingSlots);

        var booked = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = offer.MeetingSlots[0].Label
        });
        Assert.NotNull(booked.Meeting);
        Assert.False(string.IsNullOrWhiteSpace(booked.CrmLeadId));
    }

    [Fact]
    public async Task Student_traffic_is_deflected_from_calendar()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var deflect = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "I'm a student doing homework on Salesforce"
        });
        Assert.Equal(SdrGoal.Deflect, deflect.ActiveGoal);
        Assert.Equal(QualificationStatus.Disqualified, deflect.Prospect.Qualification);
    }

    [Fact]
    public async Task Instant_form_follow_up_offers_meeting_slots()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Salesforce",
        });
        await coordinator.HandleAsync(new ChatRequest { SessionId = start.SessionId, Message = "Northwind Analytics" });
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Need Salesforce licenses & implementation"
        });
        var followUp = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "aisha.rahman@northwind.example — I submitted a demo form",
            FormSubmitted = true,
            CompanyDomainHint = "northwind.example"
        });
        Assert.True(followUp.MeetingSlots.Count > 0 || followUp.ActiveGoal is SdrGoal.BookMeeting or SdrGoal.Qualify);
    }
}
