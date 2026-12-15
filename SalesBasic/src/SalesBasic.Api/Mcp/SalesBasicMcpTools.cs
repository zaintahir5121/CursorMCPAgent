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
    ISalesforceCustomerLookup salesforceLookup,
    ICatalogueService catalogue,
    ISessionStore sessions)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [McpServerTool(Name = "discovery_start"), Description("Start a new SalesBasic discovery conversation for web/Teams/Copilot clients.")]
    public async Task<string> DiscoveryStart(string channel = "mcp", CancellationToken ct = default)
    {
        var response = await coordinator.StartAsync(channel, ct);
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

    [McpServerTool(Name = "salesforce_lookup_customer"), Description("Look up an existing Salesforce account/contact/opportunities by email, company, or domain.")]
    public async Task<string> SalesforceLookupCustomer(string? email = null, string? company = null, string? domain = null, CancellationToken ct = default)
    {
        var ctx = await salesforceLookup.LookupAsync(email, company, domain, ct);
        return JsonSerializer.Serialize(ctx, JsonOptions);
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
            var started = await coordinator.StartAsync("mcp", ct);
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
            sessionId = (await coordinator.StartAsync("mcp-form", ct)).SessionId;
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
