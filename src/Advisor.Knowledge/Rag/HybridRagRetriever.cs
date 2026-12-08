using System.Text.RegularExpressions;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Advisor.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Advisor.Knowledge.Rag;

/// <summary>
/// Hybrid RAG: lexical BM25-like scoring + optional embedding cosine similarity.
/// Works fully offline for IIS when Azure OpenAI embeddings are not configured.
/// </summary>
public sealed class HybridRagRetriever : IRagRetriever
{
    private static readonly Regex TokenRegex = new("[a-z0-9]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private readonly IKnowledgeStore _store;
    private readonly IEmbeddingService _embeddings;
    private readonly RagOptions _rag;
    private readonly ILogger<HybridRagRetriever> _logger;

    public HybridRagRetriever(
        IKnowledgeStore store,
        IEmbeddingService embeddings,
        IOptions<AdvisorOptions> options,
        ILogger<HybridRagRetriever> logger)
    {
        _store = store;
        _embeddings = embeddings;
        _rag = options.Value.Rag;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RetrievalHit>> RetrieveAsync(
        string query,
        ProductDomain? domain,
        int topK,
        CancellationToken ct = default)
    {
        var chunks = _store.GetChunks(domain);
        if (chunks.Count == 0) return Array.Empty<RetrievalHit>();

        var queryTokens = Tokenize(query);
        float[]? queryEmbedding = null;
        if (_rag.UseEmbeddingsWhenAvailable && _embeddings.IsAvailable)
        {
            try
            {
                queryEmbedding = await _embeddings.EmbedAsync(query, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Embedding failed; continuing with lexical RAG only.");
            }
        }

        var scored = new List<RetrievalHit>(chunks.Count);
        foreach (var chunk in chunks)
        {
            var lexical = LexicalScore(queryTokens, chunk.Text + " " + chunk.Title);
            var vector = 0.0;
            if (queryEmbedding is not null && chunk.Embedding is not null)
            {
                vector = Cosine(queryEmbedding, chunk.Embedding);
            }

            // Weighted hybrid: lexical always on; vector boosts when present.
            var score = queryEmbedding is null
                ? lexical
                : (0.45 * lexical) + (0.55 * Math.Max(0, vector));

            if (score < _rag.MinScore) continue;

            scored.Add(new RetrievalHit
            {
                Chunk = chunk,
                Product = _store.GetProduct(chunk.ProductId),
                Score = score
            });
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Product?.Priority ?? 999)
            .Take(topK <= 0 ? _rag.TopK : topK)
            .ToList();
    }

    private static HashSet<string> Tokenize(string text)
        => TokenRegex.Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .Where(t => t.Length > 1)
            .ToHashSet();

    private static double LexicalScore(HashSet<string> queryTokens, string document)
    {
        if (queryTokens.Count == 0) return 0;
        var docTokens = Tokenize(document);
        if (docTokens.Count == 0) return 0;

        var overlap = queryTokens.Count(t => docTokens.Contains(t));
        var coverage = (double)overlap / queryTokens.Count;

        // Phrase / product-name boosts
        var lower = document.ToLowerInvariant();
        var phraseBoost = 0.0;
        foreach (var token in queryTokens.Where(t => t.Length > 4))
        {
            if (lower.Contains(token)) phraseBoost += 0.03;
        }

        return Math.Min(1.0, coverage + phraseBoost);
    }

    private static double Cosine(float[] a, float[] b)
    {
        var n = Math.Min(a.Length, b.Length);
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < n; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }
        if (na == 0 || nb == 0) return 0;
        return dot / (Math.Sqrt(na) * Math.Sqrt(nb));
    }
}
