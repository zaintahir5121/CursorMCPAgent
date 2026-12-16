using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Infrastructure.DependencyInjection;
using Xunit;

namespace SalesBasic.Tests;

public class TenantConnectionTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-tenant-tests", Guid.NewGuid().ToString("N"));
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
            "AllowDemoIntegrations": true,
            "PublicBaseUrl": "http://localhost:5088"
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
    public async Task Demo_admin_consent_connects_multiple_customers_without_passwords()
    {
        await using var sp = BuildProvider();
        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        var store = sp.GetRequiredService<ICustomerConnectionStore>();

        var a = await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Planview,
            CustomerKey = "helixops.example",
            CustomerName = "HelixOps",
            LoginHint = "admin@helixops.example"
        });
        var b = await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Salesforce,
            CustomerKey = "northwind.example",
            CustomerName = "Northwind",
            LoginHint = "it@northwind.example"
        });

        Assert.True(a.AdminConsentGranted);
        Assert.Equal(ConnectionAuthMode.Demo, a.AuthMode);
        Assert.True(b.AdminConsentGranted);
        var listed = await store.ListAsync();
        Assert.True(listed.Count >= 2);
        Assert.DoesNotContain(listed, c => string.IsNullOrWhiteSpace(c.CustomerKey));
    }

    [Fact]
    public async Task Planview_health_purchased_and_usage_work_for_sample_tenant()
    {
        await using var sp = BuildProvider();
        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        var planview = sp.GetRequiredService<IPlanviewTenantClient>();

        await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Planview,
            CustomerKey = "helixops.example",
            CustomerName = "HelixOps"
        });

        var health = await planview.HealthCheckAsync("helixops.example");
        Assert.True(health.Healthy);
        var purchased = await planview.GetPurchasedAsync("helixops.example");
        Assert.NotEmpty(purchased);
        Assert.Contains(purchased, p => p.ProductName.Contains("AdaptiveWork", StringComparison.OrdinalIgnoreCase));
        var usage = await planview.GetUsageAsync("helixops.example");
        Assert.NotEmpty(usage);
        var snap = await planview.GetSnapshotAsync("helixops.example");
        Assert.True(snap.Found);
        Assert.Contains("AdaptiveWork", snap.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_tenant_agent_returns_planview_insights()
    {
        await using var sp = BuildProvider();
        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Planview,
            CustomerKey = "helixops.example",
            CustomerName = "HelixOps"
        });

        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        // First turn may VIP-greet HelixOps; second turn should hit tenant insights.
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "HelixOps",
            CompanyDomainHint = "helixops.example"
        });
        var reply = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Run a Planview health check and show what they bought and usage",
            CompanyDomainHint = "helixops.example"
        });
        Assert.Equal("tenant", reply.Agent);
        Assert.Contains("Purchased", reply.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Usage", reply.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.True(reply.Prospect.PlanviewTenantHealthy);
    }

    [Fact]
    public async Task Chat_connect_salesforce_offers_admin_consent_without_saying_tenant()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.Empty(start.ConnectActions);

        var reply = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Connect Salesforce with my gmail.com trial you@gmail.com"
        });
        Assert.Equal("tenant", reply.Agent);
        Assert.NotEmpty(reply.ConnectActions);
        Assert.Contains(reply.ConnectActions, a => a.Provider == "Salesforce");
        Assert.Contains(reply.ConnectActions, a => a.Label.Contains("Connect your Salesforce", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("admin consent", reply.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/connect-guide.html", reply.GuideUrl);
    }

    [Fact]
    public async Task Salesforce_health_reports_not_connected_without_consent()
    {
        await using var sp = BuildProvider();
        var settings = sp.GetRequiredService<IIntegrationSettings>();
        await settings.SaveAsync(new IntegrationSettingsDto { AllowDemoIntegrations = false });

        var sf = sp.GetRequiredService<ISalesforceCustomerLookup>();
        var health = await sf.HealthCheckAsync("missing-customer");
        Assert.False(health.Healthy);
        Assert.Equal("NotConnected", health.Status);
        Assert.Equal("none", health.Source);

        var fetch = await sf.FetchAsync("missing-customer", "accounts");
        Assert.False(fetch.Ok);
        Assert.Contains("not connected", fetch.Error ?? fetch.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Salesforce_authorize_url_includes_pkce_challenge()
    {
        await using var sp = BuildProvider();
        var settings = sp.GetRequiredService<IIntegrationSettings>();
        await settings.SaveAsync(new IntegrationSettingsDto
        {
            AllowDemoIntegrations = false,
            PublicBaseUrl = "http://localhost:5283",
            SalesforceClientId = "3MVG9.test.client",
            SalesforceClientSecret = "test-secret",
            SalesforceLoginUrl = "https://login.salesforce.com"
        });

        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        var start = oauth.StartSalesforceAdminConsent(new OAuthStartRequest
        {
            CustomerKey = "my-company-dev-ed",
            CustomerName = "Trial org",
            LoginHint = "you@gmail.com"
        });

        Assert.True(start.Configured);
        Assert.False(string.IsNullOrWhiteSpace(start.AuthorizeUrl));
        Assert.Contains("code_challenge=", start.AuthorizeUrl);
        Assert.Contains("code_challenge_method=S256", start.AuthorizeUrl);
        Assert.Contains("redirect_uri=" + Uri.EscapeDataString("http://localhost:5283/api/connections/salesforce/callback"), start.AuthorizeUrl);
        Assert.Contains("PKCE", start.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Production_mode_blocks_demo_tokens_and_reports_not_connected()
    {
        await using var sp = BuildProvider();
        var settings = sp.GetRequiredService<IIntegrationSettings>();
        await settings.SaveAsync(new IntegrationSettingsDto { AllowDemoIntegrations = false });

        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        var start = oauth.StartSalesforceAdminConsent(new OAuthStartRequest
        {
            CustomerKey = "acme.example",
            CustomerName = "Acme"
        });
        Assert.False(start.Configured);
        Assert.True(start.RequiresSettings);
        Assert.True(string.IsNullOrEmpty(start.AuthorizeUrl));
        Assert.Contains("not connected", start.Message, StringComparison.OrdinalIgnoreCase);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            oauth.ConnectDemoAsync(new DemoConnectRequest
            {
                Provider = TenantProvider.Salesforce,
                CustomerKey = "acme.example"
            }));

        var planview = sp.GetRequiredService<IPlanviewTenantClient>();
        var health = await planview.HealthCheckAsync("unknown-customer");
        Assert.Equal("NotConnected", health.Status);
        Assert.Equal("none", health.Source);
    }

    [Fact]
    public async Task Chat_product_question_routes_to_knowledge_without_vendor_chip()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var reply = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is Agentforce?"
        });
        Assert.Equal("knowledge", reply.Agent);
        Assert.False(string.IsNullOrWhiteSpace(reply.Reply));
    }

    [Fact]
    public async Task BoundCustomerKey_binds_session_and_routes_crm_to_tenant()
    {
        await using var sp = BuildProvider();
        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Salesforce,
            CustomerKey = "northwind.example",
            CustomerName = "Northwind",
            LoginHint = "it@northwind.example"
        });

        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var reply = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Show my Accounts",
            BoundCustomerKey = "northwind.example",
            BoundProvider = "Salesforce"
        });

        Assert.Equal("tenant", reply.Agent);
        Assert.Equal("northwind.example", reply.Prospect.BoundCustomerKey);
        Assert.Contains("northwind.example", reply.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MCP", reply.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Mcp_bridge_invokes_salesforce_health_tool()
    {
        await using var sp = BuildProvider();
        var oauth = sp.GetRequiredService<ITenantOAuthService>();
        await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Salesforce,
            CustomerKey = "northwind.example",
            CustomerName = "Northwind"
        });

        var bridge = sp.GetRequiredService<ITenantMcpBridge>();
        var tool = await bridge.InvokeToolAsync("salesforce_health", "northwind.example");
        Assert.Equal("salesforce_health", tool.ToolName);
        Assert.False(string.IsNullOrWhiteSpace(tool.PayloadJson));

        var ask = await bridge.AnswerViaMcpAsync("northwind.example", "Run SF health check", "Salesforce");
        Assert.True(ask.Connected);
        Assert.Contains("salesforce_health", ask.ToolsUsed);
        Assert.False(string.IsNullOrWhiteSpace(ask.Answer));
        // Tests run without Azure OpenAI → must return MCP tool result and say LLM was skipped
        Assert.False(ask.UsedLlm);
        Assert.True(ask.ReturnedMcpToolResultDirectly);
        Assert.Equal("mcp-tool-result", ask.Mode);
        Assert.Contains("Company LLM is not configured", ask.LlmSkipReason);
        Assert.Contains("Company LLM not used", ask.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MCP tool result", ask.Answer, StringComparison.OrdinalIgnoreCase);

        var sfAsk = await bridge.AnswerViaMcpAsync("northwind.example", "Tell me about this org", "Salesforce");
        Assert.True(sfAsk.Connected);
        Assert.Contains(sfAsk.ToolsUsed, t => t.StartsWith("salesforce", StringComparison.Ordinal));
        Assert.True(sfAsk.ReturnedMcpToolResultDirectly);

        var pvOauth = await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = TenantProvider.Planview,
            CustomerKey = "helixops.example",
            CustomerName = "HelixOps"
        });
        Assert.NotNull(pvOauth);
        var pvAsk = await bridge.AnswerViaMcpAsync("helixops.example", "What did we buy?", "Planview");
        Assert.True(pvAsk.Connected);
        Assert.Contains("planview", pvAsk.ToolsUsed[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Connect_prompt_explains_password_stays_on_vendor()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var reply = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Connect Salesforce for acme-dev-ed admin@acme.example"
        });
        Assert.Equal("tenant", reply.Agent);
        Assert.Contains("password", reply.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("never", reply.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(reply.ConnectActions, a => a.Label.Contains("Connect your Salesforce", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Start_has_no_connect_buttons_until_tenant_needed()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        Assert.Empty(start.ConnectActions);
        Assert.DoesNotContain(start.QuickReplies, q => q.Contains("Connect", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Email_intent_asks_for_address_then_attempts_send()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        var needEmail = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Email me a summary"
        });
        Assert.Contains("email", needEmail.Reply, StringComparison.OrdinalIgnoreCase);

        var withEmail = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "My email is alex@acme.example at Acme"
        });
        Assert.NotNull(withEmail);

        var sent = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Email me a summary"
        });
        Assert.Contains("Email", sent.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            sent.Reply.Contains("sent", StringComparison.OrdinalIgnoreCase)
            || sent.Reply.Contains("not delivered", StringComparison.OrdinalIgnoreCase)
            || sent.Reply.Contains("archived", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Handoff_creates_salesforce_lead_and_contact_ids()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Both Salesforce & Planview"
        });
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Globex Corp"
        });
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "jordan@globex.example"
        });
        var handoff = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Talk to sales"
        });
        Assert.Equal(SdrGoal.LiveHandoff, handoff.ActiveGoal);
        Assert.False(string.IsNullOrWhiteSpace(handoff.CrmLeadId));
        Assert.False(string.IsNullOrWhiteSpace(handoff.Prospect.SalesforceContactId));
        Assert.Contains("Lead", handoff.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("new customer", handoff.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("First call", handoff.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Contact", handoff.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task One_message_with_company_and_email_hands_off_a_seller_brief()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "What is Agentforce?"
        });
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "We are Globex Corp, email jordan@globex.example. We need Salesforce and Planview."
        });
        var handoff = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Talk to sales"
        });

        Assert.Equal(SdrGoal.LiveHandoff, handoff.ActiveGoal);
        Assert.Contains("new customer", handoff.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Globex", handoff.Prospect.Company, StringComparison.OrdinalIgnoreCase);
        var options = sp.GetRequiredService<IOptions<SalesBasicOptions>>();
        var brief = Directory.GetFiles(Path.Combine(options.Value.AnalyticsPath, "handoff-briefs"), "*.json").Single();
        var json = await File.ReadAllTextAsync(brief);
        Assert.Contains("First call", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Agentforce", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("new-customer", json, StringComparison.OrdinalIgnoreCase);
    }
}
