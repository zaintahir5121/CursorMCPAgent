using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Advisor.Knowledge.Indexing;
using Advisor.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;


namespace Advisor.Knowledge.Store;

public sealed class FileKnowledgeStore : IKnowledgeStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly AdvisorOptions _options;
    private readonly KnowledgeChunker _chunker;
    private readonly IEmbeddingService _embeddings;
    private readonly ILogger<FileKnowledgeStore> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private ConcurrentDictionary<string, ProductRecord> _products = new(StringComparer.OrdinalIgnoreCase);
    private List<KnowledgeChunk> _chunks = [];
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public FileKnowledgeStore(
        IOptions<AdvisorOptions> options,
        KnowledgeChunker chunker,
        IEmbeddingService embeddings,
        ILogger<FileKnowledgeStore> logger)
    {
        _options = options.Value;
        _chunker = chunker;
        _embeddings = embeddings;
        _logger = logger;
    }

    public KnowledgeStats GetStats() => new()
    {
        PlanviewProducts = _products.Values.Count(p => p.Domain == ProductDomain.Planview && p.IsActive),
        SalesforceProducts = _products.Values.Count(p => p.Domain == ProductDomain.Salesforce && p.IsActive),
        TotalChunks = _chunks.Count,
        LoadedAt = _loadedAt,
        KnowledgeRoot = ResolveRoot()
    };

    public IReadOnlyList<ProductRecord> GetProducts(ProductDomain? domain = null)
        => _products.Values
            .Where(p => p.IsActive && (domain is null || p.Domain == domain))
            .OrderBy(p => p.Priority)
            .ThenBy(p => p.Name)
            .ToList();

    public ProductRecord? GetProduct(string productId)
        => _products.TryGetValue(productId, out var p) ? p : null;

    public IReadOnlyList<KnowledgeChunk> GetChunks(ProductDomain? domain = null)
        => domain is null ? _chunks : _chunks.Where(c => c.Domain == domain).ToList();

    public async Task ReloadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var root = ResolveRoot();
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "planview"));
            Directory.CreateDirectory(Path.Combine(root, "salesforce"));
            Directory.CreateDirectory(Path.Combine(root, "uploads"));
            Directory.CreateDirectory(Path.Combine(root, "documents", "planview"));
            Directory.CreateDirectory(Path.Combine(root, "documents", "salesforce"));

            var products = new ConcurrentDictionary<string, ProductRecord>(StringComparer.OrdinalIgnoreCase);
            var chunks = new List<KnowledgeChunk>();

            await LoadDomainFileAsync(Path.Combine(root, "planview", "products.json"), ProductDomain.Planview, products, ct);
            await LoadDomainFileAsync(Path.Combine(root, "salesforce", "products.json"), ProductDomain.Salesforce, products, ct);

            // Extra catalog JSON drops in uploads/
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "uploads"), "*.json"))
            {
                await LoadCatalogFileAsync(file, products, replaceDomain: false, ct);
            }

            foreach (var product in products.Values.Where(p => p.IsActive))
            {
                chunks.AddRange(_chunker.BuildChunks(product));
            }

            // Free-form documents for RAG
            foreach (var domain in new[] { ProductDomain.Planview, ProductDomain.Salesforce })
            {
                var docDir = Path.Combine(root, "documents", domain.ToString().ToLowerInvariant());
                if (!Directory.Exists(docDir)) continue;
                foreach (var file in Directory.EnumerateFiles(docDir))
                {
                    var content = await File.ReadAllTextAsync(file, ct);
                    chunks.AddRange(_chunker.BuildDocumentChunks(domain, Path.GetFileName(file), content));
                }
            }

            await _embeddings.EmbedChunksAsync(chunks, ct);

            _products = products;
            _chunks = chunks;
            _loadedAt = DateTimeOffset.UtcNow;
            _logger.LogInformation(
                "AGONEAdvisor KB loaded: {Pv} Planview, {Sf} Salesforce, {Chunks} chunks from {Root}",
                GetStats().PlanviewProducts, GetStats().SalesforceProducts, chunks.Count, root);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertProductAsync(ProductRecord product, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(product.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(product.Name);
        product.LastVerified = DateTimeOffset.UtcNow;

        await _gate.WaitAsync(ct);
        try
        {
            _products[product.Id] = product;
            await PersistDomainAsync(product.Domain, ct);
        }
        finally
        {
            _gate.Release();
        }

        await ReloadAsync(ct);
    }

    public async Task DeleteProductAsync(string productId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        ProductDomain? domain = null;
        try
        {
            if (_products.TryRemove(productId, out var existing))
            {
                domain = existing.Domain;
                await PersistDomainAsync(existing.Domain, ct);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (domain is not null) await ReloadAsync(ct);
    }

    public async Task ImportCatalogAsync(KnowledgeCatalogDocument catalog, bool replaceDomain, CancellationToken ct = default)
    {
        if (!Enum.TryParse<ProductDomain>(catalog.Domain, true, out var domain))
            throw new ArgumentException("catalog.domain must be planview or salesforce");

        await _gate.WaitAsync(ct);
        try
        {
            if (replaceDomain)
            {
                foreach (var key in _products.Where(kv => kv.Value.Domain == domain).Select(kv => kv.Key).ToList())
                    _products.TryRemove(key, out _);
            }

            foreach (var product in catalog.Products)
            {
                product.Domain = domain;
                if (string.IsNullOrWhiteSpace(product.Id))
                    product.Id = $"{domain.ToString().ToLowerInvariant()}-{Slug(product.Name)}";
                product.LastVerified = DateTimeOffset.UtcNow;
                _products[product.Id] = product;
            }

            await PersistDomainAsync(domain, ct);

            var uploadPath = Path.Combine(ResolveRoot(), "uploads", $"{domain.ToString().ToLowerInvariant()}-{DateTime.UtcNow:yyyyMMddHHmmss}.json");
            catalog.UpdatedAt = DateTimeOffset.UtcNow;
            await File.WriteAllTextAsync(uploadPath, JsonSerializer.Serialize(catalog, JsonOptions), ct);
        }
        finally
        {
            _gate.Release();
        }

        await ReloadAsync(ct);
    }

    public async Task ImportRawDocumentsAsync(ProductDomain domain, string sourceName, string content, CancellationToken ct = default)
    {
        var dir = Path.Combine(ResolveRoot(), "documents", domain.ToString().ToLowerInvariant());
        Directory.CreateDirectory(dir);
        var safe = string.Join("_", sourceName.Split(Path.GetInvalidFileNameChars()));
        if (!Path.HasExtension(safe)) safe += ".txt";
        await File.WriteAllTextAsync(Path.Combine(dir, safe), content, ct);
        await ReloadAsync(ct);
    }

    private async Task LoadDomainFileAsync(
        string path,
        ProductDomain expectedDomain,
        ConcurrentDictionary<string, ProductRecord> products,
        CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            _logger.LogWarning("KB file missing: {Path}", path);
            return;
        }

        await using var stream = File.OpenRead(path);
        var doc = await JsonSerializer.DeserializeAsync<KnowledgeCatalogDocument>(stream, JsonOptions, ct)
                  ?? new KnowledgeCatalogDocument();
        foreach (var product in doc.Products)
        {
            product.Domain = expectedDomain;
            if (string.IsNullOrWhiteSpace(product.Id))
                product.Id = $"{expectedDomain.ToString().ToLowerInvariant()}-{Slug(product.Name)}";
            products[product.Id] = product;
        }
    }

    private async Task LoadCatalogFileAsync(
        string path,
        ConcurrentDictionary<string, ProductRecord> products,
        bool replaceDomain,
        CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var doc = await JsonSerializer.DeserializeAsync<KnowledgeCatalogDocument>(stream, JsonOptions, ct);
        if (doc is null || !Enum.TryParse<ProductDomain>(doc.Domain, true, out var domain)) return;

        if (replaceDomain)
        {
            foreach (var key in products.Where(kv => kv.Value.Domain == domain).Select(kv => kv.Key).ToList())
                products.TryRemove(key, out _);
        }

        foreach (var product in doc.Products)
        {
            product.Domain = domain;
            if (string.IsNullOrWhiteSpace(product.Id))
                product.Id = $"{domain.ToString().ToLowerInvariant()}-{Slug(product.Name)}";
            products[product.Id] = product;
        }
    }

    private async Task PersistDomainAsync(ProductDomain domain, CancellationToken ct)
    {
        var path = Path.Combine(ResolveRoot(), domain.ToString().ToLowerInvariant(), "products.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var doc = new KnowledgeCatalogDocument
        {
            Domain = domain.ToString().ToLowerInvariant(),
            Version = "1.0",
            UpdatedAt = DateTimeOffset.UtcNow,
            Products = _products.Values.Where(p => p.Domain == domain).OrderBy(p => p.Priority).ThenBy(p => p.Name).ToList()
        };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(doc, JsonOptions), ct);
    }

    private string ResolveRoot()
    {
        var configured = _options.KnowledgeRoot;
        if (Path.IsPathRooted(configured)) return configured;
        // Prefer content root sibling/parent data folder for IIS publish layout
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configured)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", configured)),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), configured)),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", "..", configured))
        };
        foreach (var c in candidates)
        {
            if (Directory.Exists(c)) return c;
        }
        var fallback = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), configured));
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    private static string Slug(string name)
        => string.Join('-', name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Replace("/", "-")
            .Replace("&", "and");
}
