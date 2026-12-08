using Advisor.Core.Abstractions;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Advisor.Knowledge.Search;

/// <summary>
/// Azure AI Search hybrid retrieval (keyword + vector) and index sync from the local KB.
/// </summary>
public sealed class AzureAiSearchService : ISearchIndexSync
{
    private readonly AdvisorOptions _options;
    private readonly IKnowledgeStore _store;
    private readonly IEmbeddingService _embeddings;
    private readonly ILogger<AzureAiSearchService> _logger;

    public AzureAiSearchService(
        IOptions<AdvisorOptions> options,
        IKnowledgeStore store,
        IEmbeddingService embeddings,
        ILogger<AzureAiSearchService> logger)
    {
        _options = options.Value;
        _store = store;
        _embeddings = embeddings;
        _logger = logger;
    }

    public bool IsConfigured =>
        _options.AzureAiSearch.Enabled
        && !string.IsNullOrWhiteSpace(_options.AzureAiSearch.Endpoint)
        && !string.IsNullOrWhiteSpace(_options.AzureAiSearch.ApiKey)
        && !string.IsNullOrWhiteSpace(_options.AzureAiSearch.IndexName);

    public async Task<IReadOnlyList<RetrievalHit>> SearchAsync(string query, ProductDomain? domain, int topK, CancellationToken ct)
    {
        if (!IsConfigured) return [];

        var client = CreateSearchClient();
        var options = new SearchOptions
        {
            Size = topK <= 0 ? _options.Rag.TopK : topK,
            Filter = domain is null ? null : $"domain eq '{domain.Value.ToString().ToLowerInvariant()}'"
        };
        options.Select.Add("id");
        options.Select.Add("productId");
        options.Select.Add("domain");
        options.Select.Add("title");
        options.Select.Add("content");
        options.Select.Add("source");

        if (_embeddings.IsAvailable)
        {
            try
            {
                var vector = await _embeddings.EmbedAsync(query, ct);
                options.VectorSearch = new VectorSearchOptions
                {
                    Queries =
                    {
                        new VectorizedQuery(vector)
                        {
                            KNearestNeighborsCount = options.Size,
                            Fields = { "contentVector" }
                        }
                    }
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Embedding for AI Search failed; using keyword search only.");
            }
        }

        var response = await client.SearchAsync<SearchDocument>(query, options, ct);
        var hits = new List<RetrievalHit>();
        await foreach (var result in response.Value.GetResultsAsync())
        {
            var productId = result.Document.GetString("productId") ?? string.Empty;
            var title = result.Document.GetString("title") ?? productId;
            var content = result.Document.GetString("content") ?? string.Empty;
            var source = result.Document.GetString("source") ?? string.Empty;
            var domainText = result.Document.GetString("domain") ?? "planview";
            var score = NormalizeScore(result.Score);
            hits.Add(new RetrievalHit
            {
                Score = score,
                Product = _store.GetProduct(productId),
                Chunk = new KnowledgeChunk
                {
                    ChunkId = result.Document.GetString("id") ?? Guid.NewGuid().ToString("N"),
                    ProductId = productId,
                    Domain = domainText.Equals("salesforce", StringComparison.OrdinalIgnoreCase)
                        ? ProductDomain.Salesforce
                        : ProductDomain.Planview,
                    Title = title,
                    Text = content,
                    Source = source
                }
            });
        }

        return hits;
    }

    public async Task<int> SyncAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) return 0;

        var indexClient = CreateIndexClient();
        await indexClient.CreateOrUpdateIndexAsync(BuildIndex(), allowIndexDowntime: false, cancellationToken: ct);

        var docs = new List<SearchDocument>();
        foreach (var chunk in _store.GetChunks())
        {
            float[]? vector = chunk.Embedding;
            if (vector is null && _embeddings.IsAvailable)
            {
                try { vector = await _embeddings.EmbedAsync(chunk.Text, ct); }
                catch (Exception ex) { _logger.LogWarning(ex, "Skip embedding for {Id}", chunk.ChunkId); }
            }

            var doc = new SearchDocument
            {
                ["id"] = SanitizeKey(chunk.ChunkId),
                ["productId"] = chunk.ProductId,
                ["domain"] = chunk.Domain.ToString().ToLowerInvariant(),
                ["title"] = chunk.Title,
                ["content"] = chunk.Text,
                ["source"] = chunk.Source
            };
            if (vector is { Length: > 0 })
                doc["contentVector"] = vector;
            docs.Add(doc);
        }

        var search = CreateSearchClient();
        var uploaded = 0;
        foreach (var batch in docs.Chunk(500))
        {
            await search.UploadDocumentsAsync(batch, cancellationToken: ct);
            uploaded += batch.Length;
        }

        _logger.LogInformation("Synced {Count} chunks to Azure AI Search index {Index}", uploaded, _options.AzureAiSearch.IndexName);
        return uploaded;
    }

    private SearchIndex BuildIndex()
    {
        var dims = _options.AzureAiSearch.VectorDimensions <= 0 ? 3072 : _options.AzureAiSearch.VectorDimensions;
        var vectorSearch = new VectorSearch();
        vectorSearch.Algorithms.Add(new HnswAlgorithmConfiguration("agone-hnsw"));
        vectorSearch.Profiles.Add(new VectorSearchProfile("agone-vector-profile", "agone-hnsw"));

        var fields = new List<SearchField>
        {
            new SimpleField("id", SearchFieldDataType.String) { IsKey = true, IsFilterable = true },
            new SearchableField("title") { IsFilterable = false },
            new SearchableField("content"),
            new SimpleField("productId", SearchFieldDataType.String) { IsFilterable = true },
            new SimpleField("domain", SearchFieldDataType.String) { IsFilterable = true, IsFacetable = true },
            new SimpleField("source", SearchFieldDataType.String),
            new SearchField("contentVector", SearchFieldDataType.Collection(SearchFieldDataType.Single))
            {
                IsSearchable = true,
                VectorSearchDimensions = dims,
                VectorSearchProfileName = "agone-vector-profile"
            }
        };

        return new SearchIndex(_options.AzureAiSearch.IndexName, fields) { VectorSearch = vectorSearch };
    }

    private SearchIndexClient CreateIndexClient()
        => new(new Uri(_options.AzureAiSearch.Endpoint), new AzureKeyCredential(_options.AzureAiSearch.ApiKey));

    private SearchClient CreateSearchClient()
        => new(new Uri(_options.AzureAiSearch.Endpoint), _options.AzureAiSearch.IndexName, new AzureKeyCredential(_options.AzureAiSearch.ApiKey));

    private static string SanitizeKey(string id)
    {
        var chars = id.Where(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '=').ToArray();
        var key = new string(chars);
        return string.IsNullOrWhiteSpace(key) ? Guid.NewGuid().ToString("N") : key;
    }

    private static double NormalizeScore(double? score)
    {
        if (score is null) return 0.4;
        if (score <= 0) return 0.1;
        if (score >= 1) return Math.Min(1, 0.55 + Math.Log10(score.Value + 1) / 4);
        return score.Value;
    }
}
