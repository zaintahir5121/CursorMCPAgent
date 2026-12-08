using Advisor.Core.Abstractions;
using Advisor.Core.Models;
using Advisor.Knowledge.Search;
using Microsoft.Extensions.Logging;

namespace Advisor.Knowledge.Rag;

/// <summary>
/// Prefers Azure AI Search hybrid retrieval and falls back to the local hybrid index.
/// </summary>
public sealed class RoutingRagRetriever : IRagRetriever, IRetrievalTelemetry
{
    public const string LocalBackend = "local-hybrid";
    public const string SearchBackend = "azure-ai-search";

    private readonly HybridRagRetriever _local;
    private readonly AzureAiSearchService _search;
    private readonly ILogger<RoutingRagRetriever> _logger;

    public string LastBackend { get; private set; } = LocalBackend;

    public RoutingRagRetriever(HybridRagRetriever local, AzureAiSearchService search, ILogger<RoutingRagRetriever> logger)
    {
        _local = local;
        _search = search;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RetrievalHit>> RetrieveAsync(string query, ProductDomain? domain, int topK, CancellationToken ct = default)
    {
        if (_search.IsConfigured)
        {
            try
            {
                var remote = await _search.SearchAsync(query, domain, topK, ct);
                if (remote.Count > 0)
                {
                    LastBackend = SearchBackend;
                    return remote;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Azure AI Search query failed; falling back to local hybrid RAG.");
            }
        }

        LastBackend = LocalBackend;
        return await _local.RetrieveAsync(query, domain, topK, ct);
    }
}
