using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;
using SalesBasic.Infrastructure.Ai;

namespace SalesBasic.Infrastructure.Knowledge;

public sealed class HybridKnowledgeSearch : IKnowledgeSearch
{
    private readonly FileKnowledgeSearch _fileSearch;
    private readonly AzureOpenAiClient _ai;
    private readonly IIntegrationSettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<HybridKnowledgeSearch> _logger;
    private readonly string _vectorRoot;
    private readonly object _gate = new();

    private SalesBasicOptions _options => _settings.Current;

    public HybridKnowledgeSearch(
        IIntegrationSettings settings,
        IOptions<SalesBasicOptions> options,
        AzureOpenAiClient ai,
        IHttpClientFactory httpClientFactory,
        ILogger<HybridKnowledgeSearch> logger,
        ILoggerFactory loggerFactory)
    {
        _settings = settings;
        _ai = ai;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _fileSearch = new FileKnowledgeSearch(options, loggerFactory.CreateLogger<FileKnowledgeSearch>());
        _vectorRoot = Path.GetFullPath(settings.Current.LocalVectorPath);
        Directory.CreateDirectory(_vectorRoot);
    }

    public async Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, string? vendor = null, int top = 5, CancellationToken ct = default)
    {
        var fileTask = _fileSearch.SearchAsync(query, vendor, top, ct);
        IReadOnlyList<KnowledgeHit> azureHits = [];
        if (_options.HasAzureSearch)
        {
            try
            {
                // Search the whole index first. A vendor filter can hide the note that answers the question.
                var found = await SearchAzureAsync(query, null, top, ct);
                azureHits = found.Where(hit => BuyerRfp.Visible(hit.Vendor, hit.Source, BuyerRfp.CurrentSessionId)).ToList();
                if (!string.IsNullOrWhiteSpace(BuyerRfp.CurrentSessionId))
                {
                    var rfpHits = await SearchAzureAsync(query, BuyerRfp.Vendor, Math.Max(top, 6), ct);
                    azureHits = azureHits
                        .Concat(rfpHits.Where(hit => BuyerRfp.BelongsTo(hit.Source, BuyerRfp.CurrentSessionId)))
                        .GroupBy(hit => hit.Id, StringComparer.OrdinalIgnoreCase)
                        .Select(group => group.OrderByDescending(hit => hit.Score).First())
                        .ToList();
                }

                _logger.LogInformation("Azure AI Search returned {Count} notes for the question", azureHits.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Azure AI Search query failed; continuing with local RAG");
            }
        }

        var fileHits = await fileTask;
        var localHits = await SearchLocalVectorsAsync(query, vendor, top, ct);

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

        var merged = azureHits.Select(hit =>
            {
                hit.Source = string.IsNullOrWhiteSpace(hit.Source) ? "azure-search" : hit.Source;
                return hit;
            })
            .Concat(fileHits.Select(Normalize))
            .Concat(localHits)
            .Where(h => BuyerRfp.Visible(h.Vendor, h.Source, BuyerRfp.CurrentSessionId))
            .GroupBy(h => h.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Score).First())
            .OrderByDescending(h => azureHits.Any(azure => azure.Id == h.Id) ? 1 : 0)
            .ThenByDescending(h => h.Score)
            .ToList();

        // Keep this buyer's requirement in front when the question is about that file.
        var ownRfp = merged.Where(h => BuyerRfp.BelongsTo(h.Source, BuyerRfp.CurrentSessionId)).Take(2).ToList();
        foreach (var hit in ownRfp.AsEnumerable().Reverse())
        {
            merged.Remove(hit);
            merged.Insert(0, hit);
        }

        // Only prefer an uploaded handbook when it scores with the best hit. A weak upload must not crowd out the question.
        var best = merged.FirstOrDefault()?.Score ?? 0;
        var handbook = merged.FirstOrDefault(h =>
            !BuyerRfp.IsBuyerUpload(h.Vendor, h.Source)
            && (h.Vendor.Equals("handbook", StringComparison.OrdinalIgnoreCase)
                || h.Source.StartsWith("upload:", StringComparison.OrdinalIgnoreCase)));
        if (handbook is not null && best > 0 && handbook.Score >= best * 0.75)
        {
            merged.Remove(handbook);
            merged.Insert(0, handbook);
        }

        // Azure can fill the whole page with older notes. Keep the local catalogue notes in the same result
        // so a marketplace question is not answered from an unrelated handbook hit.
        var chosen = merged.Take(top).ToList();
        foreach (var fileHit in fileHits.Select(Normalize))
        {
            if (chosen.All(hit => !hit.Id.Equals(fileHit.Id, StringComparison.OrdinalIgnoreCase)))
            {
                chosen.Add(fileHit);
            }
        }

        return chosen;
    }

    private async Task<IReadOnlyList<KnowledgeHit>> SearchLocalVectorsAsync(string query, string? vendor, int top, CancellationToken ct)
    {
        var chunks = LoadLocalChunks();
        if (chunks.Count == 0)
        {
            return [];
        }

        var queryVec = await _ai.EmbedAsync(query, ct);
        var sessionId = BuyerRfp.CurrentSessionId;
        return chunks
            .Where(c => BuyerRfp.Visible(c.Vendor, c.Source, sessionId))
            .Where(c => vendor is null
                        || c.Vendor.Equals(vendor, StringComparison.OrdinalIgnoreCase)
                        || c.Vendor.Equals("handbook", StringComparison.OrdinalIgnoreCase)
                        || BuyerRfp.BelongsTo(c.Source, sessionId))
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
                    Snippet = Truncate(c.Content, 1600),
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
                Snippet = Truncate(d.Content ?? string.Empty, 1600),
                Source = string.IsNullOrWhiteSpace(d.Source) ? "azure-search" : d.Source,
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

    public async Task<DocumentIngestResult> IngestAsync(Stream content, string fileName, string? vendor = null, string? title = null, CancellationToken ct = default, string? source = null)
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
        var buyerUpload = string.Equals(resolvedVendor, BuyerRfp.Vendor, StringComparison.OrdinalIgnoreCase);
        var resolvedSource = string.IsNullOrWhiteSpace(source)
            ? (buyerUpload ? BuyerRfp.Source(BuyerRfp.CurrentSessionId ?? "unknown", safeName) : $"upload:{safeName}")
            : source!;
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
                Source = resolvedSource,
                FileName = safeName,
                ChunkIndex = i,
                Embedding = embedding
            });
        }

        var existing = _search.LoadLocalChunks()
            .Where(chunk => buyerUpload
                ? !string.Equals(chunk.Source, resolvedSource, StringComparison.OrdinalIgnoreCase)
                : BuyerRfp.IsBuyerUpload(chunk.Vendor, chunk.Source)
                  || !string.Equals(chunk.FileName, safeName, StringComparison.OrdinalIgnoreCase))
            .ToList();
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
        if (!buyerUpload)
        {
            AppendManifest(result);
        }

        return result;
    }

    public Task<IReadOnlyList<DocumentIngestResult>> ListAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_manifestPath))
        {
            return Task.FromResult<IReadOnlyList<DocumentIngestResult>>([]);
        }

        var list = JsonSerializer.Deserialize<List<DocumentIngestResult>>(File.ReadAllText(_manifestPath)) ?? [];
        var latest = list
            .GroupBy(item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Last())
            .ToList();
        return Task.FromResult<IReadOnlyList<DocumentIngestResult>>(latest);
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
        list.RemoveAll(item => string.Equals(item.FileName, result.FileName, StringComparison.OrdinalIgnoreCase));
        list.Add(result);
        File.WriteAllText(_manifestPath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
    }
}

public sealed class HybridRagAnswerer(
    IKnowledgeSearch search,
    AzureOpenAiClient ai,
    ILogger<HybridRagAnswerer> logger) : IRagAnswerer
{
    public Task<RagAnswer> AnswerAsync(string question, string? vendor = null, CancellationToken ct = default) =>
        AnswerAsync(question, vendor, null, ct);

    public async Task<RagAnswer> AnswerAsync(string question, string? vendor, string? buyerContext, CancellationToken ct)
    {
        var detailed = SalesReplyStyle.WantsMoreDetail(question);
        var spoken = buyerContext?.Contains("This is a spoken turn.", StringComparison.OrdinalIgnoreCase) == true;
        var language = ConversationLanguage.FromContext(buyerContext, question);
        var searchText = ConversationLanguage.SearchText(question);
        var buyerSession = BuyerRfp.SessionFromContext(buyerContext);
        using var rfpScope = BuyerRfp.Use(buyerSession);
        await NoteAsync("Checking the knowledge notes…", ct);
        var hits = await search.SearchAsync(searchText, vendor, top: 6, ct);
        var relevant = hits
            .Where(h => SalesReplyStyle.IsRelevantHit(searchText, h.Title, h.Snippet, h.Score)
                        || BuyerRfp.BelongsTo(h.Source, buyerSession))
            .OrderByDescending(h => BuyerRfp.BelongsTo(h.Source, buyerSession) ? 1 : 0)
            .ThenByDescending(h => SalesReplyStyle.TermOverlap(searchText, h.Title, h.Snippet))
            .ThenByDescending(h => h.Score)
            .Take(detailed ? 5 : 4)
            .ToList();
        logger.LogInformation("Knowledge search returned {Hits} notes, {Relevant} used, language {Language}", hits.Count, relevant.Count, language);

        if (relevant.Count == 0)
        {
            if (ai.IsConfigured)
            {
                var general = await CompleteAsync(
                    SalesReplyStyle.SystemPrompt(detailed, buyerSession is null
                        ? "The knowledge index was searched and no matching note was found. Answer only if the question is about the AG ONE marketplace, Planview, or Salesforce. Otherwise say: I can help with the AG ONE marketplace, Planview, and Salesforce. Please ask about one of those."
                        : "The buyer uploaded a requirement. The knowledge index had no matching note. Answer from the buyer context when it covers the question. If it does not, say what the marketplace notes can confirm about the AG ONE marketplace, Planview, or Salesforce.", language),
                    UserPrompt(question, vendor, buyerContext, null),
                    ct,
                    spoken && !detailed ? 180 : SalesReplyStyle.MaxOutputTokens(detailed));

                if (!string.IsNullOrWhiteSpace(general))
                {
                    general = await FinishAnswerAsync(question, general, language, detailed, spoken, ct);
                    logger.LogInformation("No relevant knowledge hit → company LLM sales answer");
                    var woven = CustomerSurvey.Weave(general.Trim(), buyerContext);
                    return new RagAnswer
                    {
                        Answer = woven,
                        Citations = [],
                        UsedLlm = true,
                        Mode = "llm-general"
                    };
                }
            }

            return new RagAnswer
            {
                Answer = CustomerSurvey.Weave(SalesReplyStyle.FallbackAnswer(question), buyerContext),
                Citations = [],
                UsedLlm = false,
                Mode = "sales-fallback"
            };
        }

        var context = string.Join("\n\n", relevant.Select((h, i) => $"[{i + 1}] {h.Title} ({h.Vendor})\n{h.Snippet}"));
        var llm = await CompleteAsync(
            SalesReplyStyle.SystemPrompt(detailed, buyerSession is null
                ? "Approved notes from the knowledge index are below. Use them when they answer the question. If a note is off-topic, ignore it. Do not answer a question that is outside the AG ONE marketplace, Planview, or Salesforce."
                : "Approved notes are below, including the buyer's uploaded requirement. Answer from that requirement and the marketplace notes. If the requirement does not cover the question, say so. Stay on the AG ONE marketplace, Planview, or Salesforce.", language),
            UserPrompt(question, vendor, buyerContext, context),
            ct,
            spoken && !detailed ? 180 : SalesReplyStyle.MaxOutputTokens(detailed));

        if (!string.IsNullOrWhiteSpace(llm))
        {
            llm = await FinishAnswerAsync(question, llm, language, detailed, spoken, ct);
            var woven = CustomerSurvey.Weave(llm.Trim(), buyerContext);
            return new RagAnswer
            {
                Answer = woven,
                Citations = relevant,
                UsedLlm = true,
                Mode = "hybrid-rag"
            };
        }

        logger.LogInformation("Knowledge hits formatted without LLM");
        return new RagAnswer
        {
            Answer = CustomerSurvey.Weave(
                SalesReplyStyle.FormatRetrieved(question, relevant.Select(h => (h.Title, h.Snippet)).ToList()),
                buyerContext),
            Citations = relevant,
            UsedLlm = false,
            Mode = "retrieval-only"
        };
    }

    private async Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct, int maxOutputTokens)
    {
        var stream = ReplyStreamAmbient.Current;
        if (stream?.IsOpen == true)
        {
            await stream.WriteAsync("status", new { text = "Checking the answer…" }, ct);
        }

        return await ai.ChatAsync(systemPrompt, userPrompt, ct, maxOutputTokens);
    }

    private static async Task NoteAsync(string text, CancellationToken ct)
    {
        var stream = ReplyStreamAmbient.Current;
        if (stream?.IsOpen == true)
        {
            await stream.WriteAsync("status", new { text }, ct);
        }
    }

    private async Task<string> FinishAnswerAsync(string question, string answer, string language, bool detailed, bool spoken, CancellationToken ct)
    {
        if (!NeedsRewrite(question, answer))
        {
            return answer;
        }

        var rewritten = await ai.ChatAsync(
            SalesReplyStyle.SystemPrompt(detailed, "Rewrite the draft as a complete professional sales answer. Keep the same language. Finish every sentence. If the question asks for a difference, name both products.", language),
            $"Customer question: {question}\nDraft answer: {answer}",
            ct,
            spoken && !detailed ? 220 : SalesReplyStyle.MaxOutputTokens(detailed));
        if (!string.IsNullOrWhiteSpace(rewritten) && !NeedsRewrite(question, rewritten))
        {
            return rewritten;
        }

        var fallback = SalesReplyStyle.FallbackAnswer(question);
        return language == "en" ? fallback : (string.IsNullOrWhiteSpace(rewritten) ? answer : rewritten);
    }

    private static bool NeedsRewrite(string question, string answer)
    {
        var text = answer.Trim();
        if (text.Length < 24 || !(text.EndsWith('.') || text.EndsWith('!') || text.EndsWith('?') || text.EndsWith('۔')))
        {
            return true;
        }

        var lower = text.ToLowerInvariant();
        if (lower.Contains("within the salesforce.") || lower.Contains("within the.") || lower.Contains("into.") || lower.EndsWith(" the."))
        {
            return true;
        }

        var asked = question.ToLowerInvariant();
        var comparison = asked.Contains("difference") || asked.Contains("compare") || asked.Contains("beza") || asked.Contains("versus") || asked.Contains(" vs ");
        if (!comparison)
        {
            return false;
        }

        var namesPortfolios = lower.Contains("portfolio");
        var namesAdaptive = lower.Contains("adaptive");
        return asked.Contains("portfolio") && asked.Contains("adaptive") && !(namesPortfolios && namesAdaptive);
    }

    private static string UserPrompt(string question, string? vendor, string? buyerContext, string? notes)
    {
        var survey = string.IsNullOrWhiteSpace(buyerContext)
            ? ""
            : $"\n\nWhat this buyer already told us, including earlier turns. Use it when it changes the answer. Do not repeat it as a form.\n{buyerContext}";
        var approved = string.IsNullOrWhiteSpace(notes) ? "" : $"\n\nApproved notes:\n{notes}";
        var comparison = question.Contains("difference", StringComparison.OrdinalIgnoreCase)
                         || question.Contains("compare", StringComparison.OrdinalIgnoreCase)
            ? "\nIf this is a comparison, say what each product is for."
            : "";
        return $"Customer question: {question}\nVendor focus: {vendor ?? "general"}{comparison}{survey}{approved}";
    }
}
