using System.ComponentModel;
using System.Text.Json;
using Advisor.Core.Abstractions;
using Advisor.Core.Models;
using Advisor.Core.Services;
using ModelContextProtocol.Server;

namespace Advisor.Web.Mcp;

[McpServerToolType]
public sealed class AgoneAdvisorMcpTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly IAdvisorService _advisor;
    private readonly IKnowledgeStore _store;
    private readonly IRagRetriever _rag;

    public AgoneAdvisorMcpTools(IAdvisorService advisor, IKnowledgeStore store, IRagRetriever rag)
    {
        _advisor = advisor;
        _store = store;
        _rag = rag;
    }

    [McpServerTool(Name = "agone_advise"), Description("AGONEAdvisor: recommend Planview or Salesforce products/licenses from a customer requirement. Returns structured JSON recommendation or clarification.")]
    public async Task<string> AdviseAsync(
        [Description("Customer requirement in plain language")] string message,
        [Description("Optional domain lock: auto | planview | salesforce")] string domainPreference = "auto",
        [Description("Optional session id for domain lock continuity")] string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var response = await _advisor.AdviseAsync(new ChatRequest
        {
            Message = message,
            DomainPreference = domainPreference,
            SessionId = sessionId
        }, cancellationToken);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "agone_rag_search"), Description("AGONEAdvisor RAG search over the Planview/Salesforce knowledge base. Returns top chunks with scores.")]
    public async Task<string> RagSearchAsync(
        [Description("Search query")] string query,
        [Description("Optional domain filter: planview | salesforce | all")] string domain = "all",
        [Description("Number of hits")] int topK = 6,
        CancellationToken cancellationToken = default)
    {
        ProductDomain? d = domain.ToLowerInvariant() switch
        {
            "planview" => ProductDomain.Planview,
            "salesforce" => ProductDomain.Salesforce,
            _ => null
        };
        var hits = await _rag.RetrieveAsync(query, d, topK, cancellationToken);
        return JsonSerializer.Serialize(hits.Select(h => new
        {
            h.Score,
            h.Chunk.ChunkId,
            h.Chunk.ProductId,
            h.Chunk.Title,
            snippet = h.Chunk.Text.Length > 240 ? h.Chunk.Text[..240] + "…" : h.Chunk.Text,
            productName = h.Product?.Name
        }), JsonOptions);
    }

    [McpServerTool(Name = "agone_list_products"), Description("List AGONEAdvisor knowledge-base products for a domain.")]
    public string ListProducts(
        [Description("Domain: planview | salesforce | all")] string domain = "all")
    {
        ProductDomain? d = domain.ToLowerInvariant() switch
        {
            "planview" => ProductDomain.Planview,
            "salesforce" => ProductDomain.Salesforce,
            _ => null
        };
        var products = _store.GetProducts(d).Select(p => new
        {
            p.Id,
            domain = p.Domain.ToString().ToLowerInvariant(),
            p.Name,
            p.Category,
            p.LicensingModel,
            p.Priority
        });
        return JsonSerializer.Serialize(products, JsonOptions);
    }

    [McpServerTool(Name = "agone_kb_stats"), Description("Return AGONEAdvisor knowledge base statistics.")]
    public string KbStats() => JsonSerializer.Serialize(_store.GetStats(), JsonOptions);
}
