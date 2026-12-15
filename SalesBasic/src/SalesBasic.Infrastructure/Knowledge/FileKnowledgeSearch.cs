using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Knowledge;

public sealed class FileKnowledgeSearch : IKnowledgeSearch
{
    private readonly IReadOnlyList<KnowledgeDocument> _docs;
    private readonly ILogger<FileKnowledgeSearch> _logger;

    public FileKnowledgeSearch(IOptions<SalesBasicOptions> options, ILogger<FileKnowledgeSearch> logger)
    {
        _logger = logger;
        var root = ResolveDataRoot(options.Value.DataPath);
        var knowledgeRoot = Path.Combine(root, "knowledge");
        _docs = Load(knowledgeRoot);
        _logger.LogInformation("Loaded {Count} knowledge documents from {Path}", _docs.Count, knowledgeRoot);
    }

    public Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, string? vendor = null, int top = 5, CancellationToken ct = default)
    {
        var terms = Tokenize(query);
        var hits = _docs
            .Where(d => vendor is null || d.Vendor.Equals(vendor, StringComparison.OrdinalIgnoreCase))
            .Select(d => new { Doc = d, Score = Score(d, terms) })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(top)
            .Select(x => new KnowledgeHit
            {
                Id = x.Doc.Id,
                Vendor = x.Doc.Vendor,
                Title = x.Doc.Title,
                Snippet = x.Doc.Summary,
                Source = x.Doc.Source,
                Score = x.Score
            })
            .ToList();

        return Task.FromResult<IReadOnlyList<KnowledgeHit>>(hits);
    }

    private static IReadOnlyList<KnowledgeDocument> Load(string knowledgeRoot)
    {
        if (!Directory.Exists(knowledgeRoot))
        {
            return [];
        }

        var list = new List<KnowledgeDocument>();
        foreach (var file in Directory.EnumerateFiles(knowledgeRoot, "*.json", SearchOption.AllDirectories))
        {
            var json = File.ReadAllText(file);
            var docs = JsonSerializer.Deserialize<List<KnowledgeDocument>>(json, JsonOptions) ?? [];
            list.AddRange(docs);
        }

        return list;
    }

    private static double Score(KnowledgeDocument doc, HashSet<string> terms)
    {
        if (terms.Count == 0)
        {
            return 0;
        }

        var hay = $"{doc.Title} {doc.Summary} {string.Join(' ', doc.Tags)}".ToLowerInvariant();
        double score = 0;
        foreach (var term in terms)
        {
            if (hay.Contains(term))
            {
                score += doc.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ? 3 : 1;
            }
        }

        return score;
    }

    private static HashSet<string> Tokenize(string query) =>
        query.ToLowerInvariant()
            .Split([' ', '\t', '\n', '?', ',', '.', '!', ';', ':'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 2)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static string ResolveDataRoot(string configured)
    {
        if (Path.IsPathRooted(configured) && Directory.Exists(configured))
        {
            return configured;
        }

        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "data")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configured)),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "data")),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), configured)),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "data")),
            Path.GetFullPath(configured)
        };

        return candidates.FirstOrDefault(Directory.Exists) ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "data"));
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class KnowledgeDocument
    {
        public string Id { get; set; } = string.Empty;
        public string Vendor { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public List<string> Tags { get; set; } = [];
    }
}
