using Microsoft.EntityFrameworkCore;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using SalesBasic.Infrastructure.Data;
using Xunit;

namespace SalesBasic.Tests;

public class HealthAndIdentityTests
{
    [Fact]
    public void Existing_customer_health_report_names_problems_and_help()
    {
        var report = new SalesforceHealthReport
        {
            Healthy = true,
            CustomerKey = "helixops.example",
            Status = "Connected",
            LatencyMs = 2200,
            RecordCounts = new Dictionary<string, int>
            {
                ["Account"] = 12,
                ["Contact"] = 0,
                ["Opportunity"] = 4,
                ["Lead"] = 40
            },
            Checks = ["userinfo OK", "Lead COUNT failed: insufficient access"]
        };

        var advice = SalesforceHealthAdvisor.Advise(report, existingCustomer: true);
        Assert.Contains(advice.Problems, p => p.Contains("2200", StringComparison.Ordinal));
        Assert.Contains(advice.Problems, p => p.Contains("insufficient access", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(advice.Problems, p => p.Contains("Contacts", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(advice.HowWeHelp);
        Assert.DoesNotContain("**Answer**", advice.Reply);
        Assert.DoesNotContain("**Next:**", advice.Reply);
        Assert.Contains("existing Salesforce customer", advice.Reply);
        Assert.DoesNotContain("I don't have", advice.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Healthy_org_still_gets_a_sales_recommendation()
    {
        var advice = SalesforceHealthAdvisor.Advise(new SalesforceHealthReport
        {
            Healthy = true,
            CustomerKey = "acme",
            Status = "Connected",
            RecordCounts = new Dictionary<string, int> { ["Account"] = 3, ["Contact"] = 8, ["Opportunity"] = 2, ["Lead"] = 1 }
        }, existingCustomer: true);

        Assert.Contains(advice.HowWeHelp, h => h.Contains("Agentforce", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Agentforce", advice.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("**Next:**", advice.Reply);
    }

    [Fact]
    public void Password_hash_roundtrips()
    {
        var hash = PasswordHasher.Hash("SalesBasic-Dev-1");
        Assert.True(PasswordHasher.Verify("SalesBasic-Dev-1", hash));
        Assert.False(PasswordHasher.Verify("wrong", hash));
    }

    [Fact]
    public void Sql_server_model_maps_operational_tables_not_knowledge_chunks()
    {
        var options = new DbContextOptionsBuilder<SalesDbContext>()
            .UseSqlServer("Server=localhost,1433;Database=SalesBasic;User Id=sa;Password=unused;TrustServerCertificate=True;Connect Timeout=1")
            .Options;
        using var db = new SalesDbContext(options);
        Assert.NotNull(db.Model.FindEntityType(typeof(AppUserEntity)));
        Assert.NotNull(db.Model.FindEntityType(typeof(ChatSessionEntity)));
        Assert.NotNull(db.Model.FindEntityType(typeof(TenantConnectionEntity)));
        Assert.NotNull(db.Model.FindEntityType(typeof(SalesActivityEntity)));
        Assert.NotNull(db.Model.FindEntityType(typeof(KnowledgeDocumentEntity)));
        Assert.NotNull(db.Model.FindEntityType(typeof(SurveyDefinitionEntity)));
        Assert.NotNull(db.Model.FindEntityType(typeof(SurveyResponseEntity)));
        Assert.DoesNotContain(db.Model.GetEntityTypes(), t => t.GetTableName() == "KnowledgeChunks");
    }
}
