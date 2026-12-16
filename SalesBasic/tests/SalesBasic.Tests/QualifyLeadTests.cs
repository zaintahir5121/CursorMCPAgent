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

public class QualifyLeadTests
{
    [Theory]
    [InlineData("Northwind has 800 employees", 800)]
    [InlineData("we have 1,200 people", 1200)]
    [InlineData("headcount is 500", 500)]
    [InlineData("500+", 500)]
    [InlineData("40 employees", 40)]
    public void Employee_count_is_read_from_the_message(string text, int expected)
    {
        Assert.Equal(expected, QualifyLead.ReadEmployees(text));
    }

    [Fact]
    public void A_range_is_not_treated_as_a_headcount()
    {
        Assert.Null(QualifyLead.ReadEmployees("50 to 200 employees"));
    }

    [Fact]
    public async Task A_company_of_500_or_more_creates_a_salesforce_contact()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var answer = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Northwind has 800 employees and wants Agentforce"
        });

        Assert.Equal(800, answer.Prospect.EmployeeCount);
        Assert.Equal("Northwind", answer.Prospect.Company);
        Assert.Equal(QualificationStatus.Qualified, answer.Prospect.Qualification);
        Assert.False(string.IsNullOrWhiteSpace(answer.Prospect.SalesforceContactId));
        Assert.Contains("qualifies", answer.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Salesforce Contact", answer.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AG ONE", answer.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_smaller_company_does_not_create_a_contact()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var answer = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Northwind has 40 employees and wants Agentforce"
        });

        Assert.Equal(40, answer.Prospect.EmployeeCount);
        Assert.True(string.IsNullOrWhiteSpace(answer.Prospect.SalesforceContactId));
        Assert.Contains("500", answer.Reply);
        Assert.Contains("not created", answer.Reply, StringComparison.OrdinalIgnoreCase);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-qualify-tests", Guid.NewGuid().ToString("N"));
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
