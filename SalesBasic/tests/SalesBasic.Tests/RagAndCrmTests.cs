using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Infrastructure.DependencyInjection;
using Xunit;

namespace SalesBasic.Tests;

public class RagAndCrmTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-rag-tests", Guid.NewGuid().ToString("N"));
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
    public async Task Handbook_upload_is_searchable_via_rag()
    {
        await using var sp = BuildProvider();
        var ingester = sp.GetRequiredService<IDocumentIngester>();
        var search = sp.GetRequiredService<IKnowledgeSearch>();
        var rag = sp.GetRequiredService<IRagAnswerer>();

        var bytes = Encoding.UTF8.GetBytes(
            "Avantra partner handbook. Agentforce seat licensing requires named-user SKUs. " +
            "Planview AdaptiveWork PPM packages include portfolio dashboards for PMO buyers.");
        await using var stream = new MemoryStream(bytes);
        var result = await ingester.IngestAsync(stream, "partner-handbook.txt", "handbook", "Partner handbook");
        Assert.True(result.ChunkCount >= 1);
        Assert.Contains("local", result.IndexMode, StringComparison.OrdinalIgnoreCase);

        var hits = await search.SearchAsync("Agentforce seat licensing", top: 3);
        Assert.Contains(hits, h => h.Snippet.Contains("Agentforce", StringComparison.OrdinalIgnoreCase)
                                    || h.Title.Contains("handbook", StringComparison.OrdinalIgnoreCase));

        var answer = await rag.AnswerAsync("What does the handbook say about Agentforce licensing?");
        Assert.False(string.IsNullOrWhiteSpace(answer.Answer));
        Assert.NotEmpty(answer.Citations);
    }

    [Fact]
    public async Task Salesforce_sample_customer_lookup_enriches_session()
    {
        await using var sp = BuildProvider();
        var lookup = sp.GetRequiredService<ISalesforceCustomerLookup>();
        var ctx = await lookup.LookupAsync("alex@helixops.example", "HelixOps");
        Assert.True(ctx.Found);
        Assert.True(ctx.IsExistingCustomer);
        Assert.Equal("001SAMPLEHELIX01", ctx.AccountId);

        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var reply = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "I'm Alex Rivera at HelixOps, alex@helixops.example — existing customer looking to expand Agentforce"
        });
        Assert.True(reply.Prospect.IsExistingCustomer);
        Assert.False(string.IsNullOrWhiteSpace(reply.Prospect.SalesforceAccountId));
        Assert.False(string.IsNullOrWhiteSpace(reply.Prospect.SalesforceContextSummary));
    }

    [Fact]
    public async Task Meeting_scheduler_offers_bookable_slots()
    {
        await using var sp = BuildProvider();
        var scheduler = sp.GetRequiredService<IMeetingScheduler>();
        var prospect = new ProspectProfile { Company = "HelixOps", Email = "alex@helixops.example", TargetAccountOwner = "Jordan Lee" };
        var slots = await scheduler.OfferSlotsAsync(prospect, 3);
        Assert.Equal(3, slots.Count);
        var booked = await scheduler.BookAsync(slots[0].Label, prospect, slots);
        Assert.NotNull(booked);
        Assert.Equal(slots[0].Id, booked!.SlotId);
    }
}
