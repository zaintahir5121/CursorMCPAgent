using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Ai;

namespace SalesBasic.Infrastructure.Knowledge;

public sealed class HybridKnowledgeSearch : IKnowledgeSearch
{
    private readonly FileKnowledgeSearch _fileSearch;
    private readonly AzureOpenAiClient _ai;
    private readonly SalesBasicOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<HybridKnowledgeSearch> _logger;
    private readonly string _vectorRoot;
    private readonly object _gate = new();

    public HybridKnowledgeSearch(
        IOptions<SalesBasicOptions> options,
        AzureOpenAiClient ai,
        IHttpClientFactory httpClientFactory,
        ILogger<HybridKnowledgeSearch> logger,
        ILoggerFactory loggerFactory)
    {
        _options = options.Value;
        _ai = ai;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _fileSearch = new FileKnowledgeSearch(options, loggerFactory.CreateLogger<FileKnowledgeSearch>());
        _vectorRoot = Path.GetFullPath(_options.LocalVectorPath);
        Directory.CreateDirectory(_vectorRoot);
    }

    public async Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, string? vendor = null, int top = 5, CancellationToken ct = default)
    {
        var fileHits = await _fileSearch.SearchAsync(query, vendor, top, ct);
        var localHits = await SearchLocalVectorsAsync(query, vendor, top, ct);
        IReadOnlyList<KnowledgeHit> azureHits = [];
        if (_options.HasAzureSearch)
        {
            try
            {
                azureHits = await SearchAzureAsync(query, vendor, top, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Azure AI Search query failed; continuing with local RAG");
            }
        }

        static KnowledgeHit Normalize(KnowledgeHit h) => new()
        {
            Id = h.Id,
            Vendor = h.Vendor,
            Title = h.Title,
            Snippet = h.Snippet,
            Source = h.Source,
            // Keyword scores are often 1–10+; map them so cosine/vector scores (0–1) can compete.
            Score = h.Score > 1.5 ? Math.Min(1.0, h.Score / 8.0) : h.Score
        };

        // Prefer at least one uploaded/handbook hit when present.
        var merged = fileHits.Select(Normalize)
            .Concat(localHits)
            .Concat(azureHits)
            .GroupBy(h => h.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Score).First())
            .OrderByDescending(h => h.Score)
            .ToList();

        var handbook = merged.FirstOrDefault(h =>
            h.Vendor.Equals("handbook", StringComparison.OrdinalIgnoreCase)
            || h.Source.StartsWith("upload:", StringComparison.OrdinalIgnoreCase));
        if (handbook is not null)
        {
            merged.Remove(handbook);
            merged.Insert(0, handbook);
        }

        return merged.Take(top).ToList();
    }

    private async Task<IReadOnlyList<KnowledgeHit>> SearchLocalVectorsAsync(string query, string? vendor, int top, CancellationToken ct)
    {
        var chunks = LoadLocalChunks();
        if (chunks.Count == 0)
        {
            return [];
        }

        var queryVec = await _ai.EmbedAsync(query, ct);
        return chunks
            .Where(c => vendor is null || c.Vendor.Equals(vendor, StringComparison.OrdinalIgnoreCase) || c.Vendor.Equals("handbook", StringComparison.OrdinalIgnoreCase))
            .Select(c =>
            {
                var score = c.Embedding is { Length: > 0 }
                    ? AzureOpenAiClient.Cosine(queryVec, c.Embedding)
                    : KeywordScore(c.Content + " " + c.Title, query);
                return new KnowledgeHit
                {
                    Id = c.Id,
                    Vendor = c.Vendor,
                    Title = c.Title,
                    Snippet = Truncate(c.Content, 420),
                    Source = string.IsNullOrWhiteSpace(c.Source) ? c.FileName : c.Source,
                    Score = score
                };
            })
            .Where(h => h.Score > 0.05)
            .OrderByDescending(h => h.Score)
            .Take(top)
            .ToList();
    }

    private async Task<IReadOnlyList<KnowledgeHit>> SearchAzureAsync(string query, string? vendor, int top, CancellationToken ct)
    {
        var vector = await _ai.EmbedAsync(query, ct);
        var client = _httpClientFactory.CreateClient(nameof(AzureOpenAiClient));
        var url = $"{_options.AzureSearchEndpoint.TrimEnd('/')}/indexes/{_options.AzureSearchIndexName}/docs/search?api-version=2024-07-01";
        var filter = string.IsNullOrWhiteSpace(vendor) ? null : $"vendor eq '{vendor.Replace("'", "''")}'";
        var body = new Dictionary<string, object?>
        {
            ["search"] = query,
            ["top"] = top,
            ["vectorQueries"] = new object[]
            {
                new
                {
                    kind = "vector",
                    vector,
                    fields = "contentVector",
                    k = top
                }
            }
        };
        if (filter is not null)
        {
            body["filter"] = filter;
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("api-key", _options.AzureSearchApiKey);
        using var res = await client.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        var payload = await JsonSerializer.DeserializeAsync<AzureSearchResponse>(stream, JsonOpts, ct);
        return (payload?.Value ?? [])
            .Select(d => new KnowledgeHit
            {
                Id = d.Id ?? Guid.NewGuid().ToString("N"),
                Vendor = d.Vendor ?? "handbook",
                Title = d.Title ?? d.FileName ?? "Document",
                Snippet = Truncate(d.Content ?? string.Empty, 420),
                Source = d.Source ?? d.FileName ?? "azure-search",
                Score = d.Score ?? 0
            })
            .ToList();
    }

    internal List<IndexedDocumentChunk> LoadLocalChunks()
    {
        lock (_gate)
        {
            var path = Path.Combine(_vectorRoot, "chunks.json");
            if (!File.Exists(path))
            {
                return [];
            }

            return JsonSerializer.Deserialize<List<IndexedDocumentChunk>>(File.ReadAllText(path), JsonOpts) ?? [];
        }
    }

    internal void SaveLocalChunks(List<IndexedDocumentChunk> chunks)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(_vectorRoot);
            var path = Path.Combine(_vectorRoot, "chunks.json");
            File.WriteAllText(path, JsonSerializer.Serialize(chunks, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static double KeywordScore(string haystack, string query)
    {
        var terms = query.ToLowerInvariant().Split([' ', '\t', '\n', '?', ',', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 2).ToArray();
        if (terms.Length == 0)
        {
            return 0;
        }

        var hay = haystack.ToLowerInvariant();
        return terms.Count(t => hay.Contains(t)) / (double)terms.Length;
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max].TrimEnd() + "…";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed class AzureSearchResponse
    {
        public List<AzureSearchDoc> Value { get; set; } = [];
    }

    private sealed class AzureSearchDoc
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public string? Vendor { get; set; }
        public string? Content { get; set; }
        public string? Source { get; set; }
        public string? FileName { get; set; }
        [JsonPropertyName("@search.score")]
        public double? Score { get; set; }
    }
}

public sealed class HandbookDocumentIngester : IDocumentIngester
{
    private readonly HybridKnowledgeSearch _search;
    private readonly AzureOpenAiClient _ai;
    private readonly SalesBasicOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<HandbookDocumentIngester> _logger;
    private readonly string _uploadsRoot;
    private readonly string _manifestPath;

    public HandbookDocumentIngester(
        HybridKnowledgeSearch search,
        AzureOpenAiClient ai,
        IOptions<SalesBasicOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<HandbookDocumentIngester> logger)
    {
        _search = search;
        _ai = ai;
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _uploadsRoot = Path.GetFullPath(_options.UploadsPath);
        Directory.CreateDirectory(_uploadsRoot);
        _manifestPath = Path.Combine(_uploadsRoot, "manifest.json");
    }

    public async Task<DocumentIngestResult> IngestAsync(Stream content, string fileName, string? vendor = null, string? title = null, CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(fileName);
        var documentId = Guid.NewGuid().ToString("N");
        var dest = Path.Combine(_uploadsRoot, $"{documentId}_{safeName}");
        await using (var fs = File.Create(dest))
        {
            await content.CopyToAsync(fs, ct);
        }

        await using var read = File.OpenRead(dest);
        var text = DocumentTextExtractor.Extract(read, safeName);
        var pieces = DocumentTextExtractor.Chunk(text);
        if (pieces.Count == 0)
        {
            return new DocumentIngestResult
            {
                DocumentId = documentId,
                FileName = safeName,
                ChunkCount = 0,
                IndexMode = "none",
                Message = "No extractable text found in the upload."
            };
        }

        var resolvedVendor = string.IsNullOrWhiteSpace(vendor) ? "handbook" : vendor!;
        var resolvedTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(safeName) : title!;
        var chunks = new List<IndexedDocumentChunk>();
        for (var i = 0; i < pieces.Count; i++)
        {
            var embedding = await _ai.EmbedAsync(pieces[i], ct);
            chunks.Add(new IndexedDocumentChunk
            {
                Id = $"{documentId}_{i}",
                DocumentId = documentId,
                Title = resolvedTitle,
                Vendor = resolvedVendor,
                Content = pieces[i],
                Source = $"upload:{safeName}",
                FileName = safeName,
                ChunkIndex = i,
                Embedding = embedding
            });
        }

        var existing = _search.LoadLocalChunks();
        existing.AddRange(chunks);
        _search.SaveLocalChunks(existing);

        var mode = "local";
        if (_options.HasAzureSearch)
        {
            try
            {
                await _ai.EnsureSearchIndexAsync(ct);
                await UploadAzureChunksAsync(chunks, ct);
                mode = "azure-search";
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Azure Search indexing failed; local vectors retained");
                mode = "local-fallback";
            }
        }

        var result = new DocumentIngestResult
        {
            DocumentId = documentId,
            FileName = safeName,
            ChunkCount = chunks.Count,
            IndexMode = mode,
            Message = $"Indexed {chunks.Count} chunks from {safeName} ({mode})."
        };
        AppendManifest(result);
        return result;
    }

    public Task<IReadOnlyList<DocumentIngestResult>> ListAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_manifestPath))
        {
            return Task.FromResult<IReadOnlyList<DocumentIngestResult>>([]);
        }

        var list = JsonSerializer.Deserialize<List<DocumentIngestResult>>(File.ReadAllText(_manifestPath)) ?? [];
        return Task.FromResult<IReadOnlyList<DocumentIngestResult>>(list);
    }

    private async Task UploadAzureChunksAsync(List<IndexedDocumentChunk> chunks, CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient(nameof(AzureOpenAiClient));
        var url = $"{_options.AzureSearchEndpoint.TrimEnd('/')}/indexes/{_options.AzureSearchIndexName}/docs/index?api-version=2024-07-01";
        var docs = chunks.Select(c => new Dictionary<string, object?>
        {
            ["@search.action"] = "upload",
            ["id"] = c.Id,
            ["documentId"] = c.DocumentId,
            ["title"] = c.Title,
            ["vendor"] = c.Vendor,
            ["content"] = c.Content,
            ["source"] = c.Source,
            ["fileName"] = c.FileName,
            ["chunkIndex"] = c.ChunkIndex,
            ["contentVector"] = c.Embedding
        }).ToList();

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { value = docs }), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("api-key", _options.AzureSearchApiKey);
        using var res = await client.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }

    private void AppendManifest(DocumentIngestResult result)
    {
        var list = File.Exists(_manifestPath)
            ? JsonSerializer.Deserialize<List<DocumentIngestResult>>(File.ReadAllText(_manifestPath)) ?? []
            : [];
        list.Add(result);
        File.WriteAllText(_manifestPath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
    }
}

public sealed class HybridRagAnswerer(
    IKnowledgeSearch search,
    AzureOpenAiClient ai,
    ILogger<HybridRagAnswerer> logger) : IRagAnswerer
{
    public async Task<RagAnswer> AnswerAsync(string question, string? vendor = null, CancellationToken ct = default)
    {
        var hits = await search.SearchAsync(question, vendor, top: 5, ct);
        if (hits.Count == 0)
        {
            // No RAG hits → company GPT (when configured) with a clear sales-advisor answer
            if (ai.IsConfigured)
            {
                var general = await ai.ChatAsync(
                    """
                    You are SalesBasic, a helpful B2B sales advisor for Salesforce and Planview partners.
                    The knowledge base has no matching handbook snippets for this question.
                    Answer clearly and accurately from general product knowledge.
                    Structure the reply for chat:
                    - Start with a one-sentence direct answer
                    - Then 3–6 short bullets for key points
                    - End with one short suggested next step (meeting, package recommendation, or clarifying question)
                    Do not invent customer CRM records, prices, or tenant-specific data.
                    Do not mention "RAG", "embeddings", or internal retrieval.
                    Keep it concise and scannable.
                    """,
                    $"Customer question: {question}\nVendor focus hint: {vendor ?? "general"}",
                    ct);

                if (!string.IsNullOrWhiteSpace(general))
                {
                    logger.LogInformation("RAG empty → company LLM general answer");
                    return new RagAnswer
                    {
                        Answer = general.Trim(),
                        Citations = [],
                        UsedLlm = true,
                        Mode = "llm-general"
                    };
                }
            }

            return new RagAnswer
            {
                Answer =
                    "I don't have handbook coverage for that yet, and the company LLM isn't available right now.\n\n" +
                    "Try asking about Agentforce, Sales Cloud, Planview AdaptiveWork, licensing, or upload a handbook PDF. " +
                    "I can also **book a meeting** or **talk to sales**.",
                Citations = [],
                UsedLlm = false,
                Mode = "empty"
            };
        }

        var context = string.Join("\n\n", hits.Select((h, i) => $"[{i + 1}] {h.Title} ({h.Vendor})\n{h.Snippet}\nSource: {h.Source}"));
        var llm = await ai.ChatAsync(
            """
            You are SalesBasic, a sales advisor for Salesforce and Planview partners.
            Answer primarily from the provided context and cite sources as [n].
            Structure for chat: one-sentence lead, then short bullets, then one next-step line.
            If context is thin, say what is known vs what needs a human / connected tenant.
            Do not invent CRM rows or live org facts.
            """,
            $"Question: {question}\n\nContext:\n{context}",
            ct);

        if (!string.IsNullOrWhiteSpace(llm))
        {
            return new RagAnswer
            {
                Answer = llm.Trim(),
                Citations = hits,
                UsedLlm = true,
                Mode = "hybrid-rag"
            };
        }

        var sb = new StringBuilder();
        sb.AppendLine("Here's what I found in our knowledge base:");
        sb.AppendLine();
        foreach (var hit in hits.Take(3))
        {
            sb.AppendLine($"**{hit.Title}** ({hit.Vendor})");
            sb.AppendLine(hit.Snippet);
            sb.AppendLine($"_Source: {hit.Source}_");
            sb.AppendLine();
        }

        logger.LogInformation("RAG fell back to citation summary (no LLM reply)");
        return new RagAnswer
        {
            Answer = sb.ToString().Trim(),
            Citations = hits,
            UsedLlm = false,
            Mode = ai.IsConfigured ? "retrieval-only" : "keyword"
        };
    }
}
