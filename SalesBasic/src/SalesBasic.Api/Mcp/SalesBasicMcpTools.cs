using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Api.Mcp;

[McpServerToolType]
public sealed class SalesBasicMcpTools(
    ICoordinator coordinator,
    IKnowledgeSearch knowledge,
    IRagAnswerer rag,
    ITenantOAuthService oauth,
    ICustomerConnectionStore connections,
    ICatalogueService catalogue,
    ISessionStore sessions,
    ITenantMcpBridge mcpBridge)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [McpServerTool(Name = "discovery_start"), Description("Start a new SalesBasic discovery conversation for web/Teams/Copilot clients.")]
    public async Task<string> DiscoveryStart(string channel = "mcp", CancellationToken ct = default)
    {
        var response = await coordinator.StartAsync(channel, ct: ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "discovery_capture"), Description("Send a user message through discovery/orchestration and return the agent reply plus prospect profile.")]
    public async Task<string> DiscoveryCapture(string message, string? sessionId = null, string channel = "mcp", CancellationToken ct = default)
    {
        var response = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = sessionId,
            Message = message,
            Channel = channel
        }, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "knowledge_search"), Description("Search the hybrid RAG index (file knowledge + uploaded handbooks + Azure AI Search when configured).")]
    public async Task<string> KnowledgeSearch(string query, string? vendor = null, int top = 5, CancellationToken ct = default)
    {
        var hits = await knowledge.SearchAsync(query, vendor, top, ct);
        return JsonSerializer.Serialize(hits, JsonOptions);
    }

    [McpServerTool(Name = "knowledge_rag_answer"), Description("Answer a question with hybrid RAG (embeddings + GPT-4.2 when Azure OpenAI is configured).")]
    public async Task<string> KnowledgeRagAnswer(string question, string? vendor = null, CancellationToken ct = default)
    {
        var answer = await rag.AnswerAsync(question, vendor, ct);
        return JsonSerializer.Serialize(answer, JsonOptions);
    }

    [McpServerTool(Name = "salesforce_lookup_customer"), Description("Look up an existing Salesforce account/contact/opportunities by email, company, or domain (connected customer MCP).")]
    public async Task<string> SalesforceLookupCustomer(string? email = null, string? company = null, string? domain = null, CancellationToken ct = default)
    {
        var result = await mcpBridge.InvokeToolAsync("salesforce_lookup_customer", domain ?? company ?? "default",
            new Dictionary<string, string?> { ["email"] = email, ["company"] = company }, ct);
        return result.PayloadJson;
    }

    [McpServerTool(Name = "salesforce_health"), Description("Salesforce MCP: live health/userinfo/object counts for a connected customerKey after admin consent.")]
    public async Task<string> SalesforceHealth(string customerKey, CancellationToken ct = default)
    {
        var result = await mcpBridge.InvokeToolAsync("salesforce_health", customerKey, null, ct);
        return result.PayloadJson;
    }

    [McpServerTool(Name = "salesforce_fetch"), Description("Salesforce MCP: fetch accounts|contacts|opportunities|leads|users for a connected customerKey.")]
    public async Task<string> SalesforceFetch(string customerKey, string resource = "accounts", int limit = 10, CancellationToken ct = default)
    {
        var result = await mcpBridge.InvokeToolAsync("salesforce_fetch", customerKey,
            new Dictionary<string, string?> { ["resource"] = resource, ["limit"] = limit.ToString() }, ct);
        return result.PayloadJson;
    }

    [McpServerTool(Name = "salesforce_snapshot"), Description("Salesforce MCP: health + sample CRM rows for a connected customerKey.")]
    public async Task<string> SalesforceSnapshot(string customerKey, CancellationToken ct = default)
    {
        var result = await mcpBridge.InvokeToolAsync("salesforce_snapshot", customerKey, null, ct);
        return result.PayloadJson;
    }

    [McpServerTool(Name = "planview_tenant_health"), Description("Planview MCP: customer-tenant health check (admin-consent connection).")]
    public async Task<string> PlanviewTenantHealth(string customerKey, CancellationToken ct = default)
    {
        var result = await mcpBridge.InvokeToolAsync("planview_tenant_health", customerKey, null, ct);
        return result.PayloadJson;
    }

    [McpServerTool(Name = "planview_tenant_snapshot"), Description("Planview MCP: purchased entitlements + usage for a connected customer tenant.")]
    public async Task<string> PlanviewTenantSnapshot(string customerKey, CancellationToken ct = default)
    {
        var result = await mcpBridge.InvokeToolAsync("planview_tenant_snapshot", customerKey, null, ct);
        return result.PayloadJson;
    }

    [McpServerTool(Name = "tenant_mcp_ask"), Description("Ask anything about a connected Salesforce or Planview customer: MCP tools run first, then company LLM. If LLM is unavailable, returns MCP tool results with an explicit skip reason.")]
    public async Task<string> TenantMcpAsk(string customerKey, string question, string? provider = null, CancellationToken ct = default)
    {
        var reply = await mcpBridge.AnswerViaMcpAsync(customerKey, question, provider, ct);
        return JsonSerializer.Serialize(reply, JsonOptions);
    }

    [McpServerTool(Name = "salesforce_ask"), Description("Ask anything about a connected Salesforce org. Runs Salesforce MCP tools then company LLM; on LLM failure returns MCP results directly.")]
    public async Task<string> SalesforceAsk(string customerKey, string question, CancellationToken ct = default)
    {
        var reply = await mcpBridge.AnswerViaMcpAsync(customerKey, question, "Salesforce", ct);
        return JsonSerializer.Serialize(reply, JsonOptions);
    }

    [McpServerTool(Name = "planview_ask"), Description("Ask anything about a connected Planview tenant. Runs Planview MCP tools then company LLM; on LLM failure returns MCP results directly.")]
    public async Task<string> PlanviewAsk(string customerKey, string question, CancellationToken ct = default)
    {
        var reply = await mcpBridge.AnswerViaMcpAsync(customerKey, question, "Planview", ct);
        return JsonSerializer.Serialize(reply, JsonOptions);
    }

    [McpServerTool(Name = "tenant_connect_demo"), Description("Demo admin-consent connect for Salesforce/Planview/Entra without username/password (multi-customer).")]
    public async Task<string> TenantConnectDemo(string provider, string customerKey, string? customerName = null, string? loginHint = null, CancellationToken ct = default)
    {
        if (!Enum.TryParse<TenantProvider>(provider, true, out var parsed))
        {
            parsed = TenantProvider.Planview;
        }

        var conn = await oauth.ConnectDemoAsync(new DemoConnectRequest
        {
            Provider = parsed,
            CustomerKey = customerKey,
            CustomerName = customerName,
            LoginHint = loginHint
        }, ct);
        return JsonSerializer.Serialize(conn, JsonOptions);
    }

    [McpServerTool(Name = "tenant_list_connections"), Description("List connected customer tenants (Salesforce/Planview/Entra) without exposing access tokens.")]
    public async Task<string> TenantListConnections(string? provider = null, CancellationToken ct = default)
    {
        TenantProvider? filter = null;
        if (!string.IsNullOrWhiteSpace(provider) && Enum.TryParse<TenantProvider>(provider, true, out var parsed))
        {
            filter = parsed;
        }

        var list = await connections.ListAsync(filter, ct);
        var publicViews = list.Select(c => new
        {
            c.ConnectionId,
            c.Provider,
            c.AuthMode,
            c.CustomerKey,
            c.CustomerName,
            c.AdminConsentGranted,
            c.Status,
            c.ConnectedAt,
            HasRefreshToken = !string.IsNullOrWhiteSpace(c.RefreshToken)
        });
        return JsonSerializer.Serialize(publicViews, JsonOptions);
    }

    [McpServerTool(Name = "advisory_recommend"), Description("Recommend catalogue packages for a prospect profile JSON payload.")]
    public async Task<string> AdvisoryRecommend(string company, string interest, string? painPoint = null, CancellationToken ct = default)
    {
        var prospect = new ProspectProfile
        {
            Company = company,
            PainPoint = painPoint,
            Interest = ParseInterest(interest)
        };
        var skus = await catalogue.RecommendAsync(prospect, ct);
        return JsonSerializer.Serialize(skus, JsonOptions);
    }

    [McpServerTool(Name = "ask_advisor"), Description("Ask the SalesBasic coordinator a free-form sales advisory question in an existing or new session.")]
    public async Task<string> AskAdvisor(string question, string? sessionId = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            var started = await coordinator.StartAsync("mcp", ct: ct);
            sessionId = started.SessionId;
        }

        var response = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = sessionId,
            Message = question,
            Channel = "mcp"
        }, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "advisory_handoff"), Description("Create Salesforce lead/opportunity records and notify sales for a session.")]
    public async Task<string> AdvisoryHandoff(string sessionId, CancellationToken ct = default)
    {
        var packet = await coordinator.HandoffAsync(sessionId, ct);
        return JsonSerializer.Serialize(packet, JsonOptions);
    }

    [McpServerTool(Name = "advisory_book_meeting"), Description("Piper-style meeting booking: offer or confirm a calendar slot for a session.")]
    public async Task<string> AdvisoryBookMeeting(string sessionId, string? slotLabelOrId = null, CancellationToken ct = default)
    {
        var response = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = sessionId,
            Message = string.IsNullOrWhiteSpace(slotLabelOrId) ? "Book a meeting" : slotLabelOrId,
            Channel = "mcp"
        }, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "discovery_form_followup"), Description("Instant form follow-up play: qualify ICP and push to meeting booking.")]
    public async Task<string> DiscoveryFormFollowUp(string message, string? sessionId = null, string? companyDomainHint = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            sessionId = (await coordinator.StartAsync("mcp-form", ct: ct)).SessionId;
        }

        var response = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = sessionId,
            Message = message,
            Channel = "mcp-form",
            FormSubmitted = true,
            CompanyDomainHint = companyDomainHint
        }, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "discovery_get_session"), Description("Fetch a conversation session by id.")]
    public async Task<string> DiscoveryGetSession(string sessionId, CancellationToken ct = default)
    {
        var session = await sessions.FindAsync(sessionId, ct)
                      ?? throw new InvalidOperationException($"Session '{sessionId}' was not found.");
        return JsonSerializer.Serialize(session, JsonOptions);
    }

    private static VendorFocus ParseInterest(string interest) => interest.Trim().ToLowerInvariant() switch
    {
        "salesforce" or "sf" or "sfdc" => VendorFocus.Salesforce,
        "planview" or "pv" => VendorFocus.Planview,
        "both" or "dual" => VendorFocus.Both,
        _ => VendorFocus.Unknown
    };
}
