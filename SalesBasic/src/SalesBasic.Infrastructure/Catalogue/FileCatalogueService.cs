using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Knowledge;

namespace SalesBasic.Infrastructure.Catalogue;

public sealed class FileCatalogueService : ICatalogueService
{
    private readonly IReadOnlyList<CatalogueSku> _skus;
    private readonly ILogger<FileCatalogueService> _logger;

    public FileCatalogueService(IOptions<SalesBasicOptions> options, ILogger<FileCatalogueService> logger)
    {
        _logger = logger;
        var root = FileKnowledgeSearch.ResolveDataRoot(options.Value.DataPath);
        var path = Path.Combine(root, "catalogues", "partner-catalogue.json");
        _skus = File.Exists(path)
            ? JsonSerializer.Deserialize<List<CatalogueSku>>(File.ReadAllText(path), new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? []
            : [];
        _logger.LogInformation("Loaded {Count} catalogue SKUs from {Path}", _skus.Count, path);
    }

    public Task<IReadOnlyList<CatalogueSku>> GetAllAsync(CancellationToken ct = default) =>
        Task.FromResult(_skus);

    public Task<CatalogueSku?> GetByIdAsync(string id, CancellationToken ct = default) =>
        Task.FromResult(_skus.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase)));

    public Task<IReadOnlyList<CatalogueSku>> RecommendAsync(ProspectProfile prospect, CancellationToken ct = default)
    {
        IEnumerable<CatalogueSku> query = _skus;

        query = prospect.Interest switch
        {
            VendorFocus.Salesforce => query.Where(s =>
                s.Vendor.Equals("Salesforce", StringComparison.OrdinalIgnoreCase) ||
                s.Vendor.Equals("AG ONE", StringComparison.OrdinalIgnoreCase)),
            VendorFocus.Planview => query.Where(s =>
                s.Vendor.Equals("Planview", StringComparison.OrdinalIgnoreCase) ||
                s.Vendor.Equals("AG ONE", StringComparison.OrdinalIgnoreCase)),
            VendorFocus.Both => query.Where(s =>
                s.Vendor.Equals("Salesforce", StringComparison.OrdinalIgnoreCase) ||
                s.Vendor.Equals("Planview", StringComparison.OrdinalIgnoreCase) ||
                s.Vendor.Equals("AG ONE", StringComparison.OrdinalIgnoreCase) ||
                s.Tags.Any(t => t.Contains("integration", StringComparison.OrdinalIgnoreCase) ||
                                t.Contains("bundle", StringComparison.OrdinalIgnoreCase))),
            _ => query
        };

        if (!string.IsNullOrWhiteSpace(prospect.PainPoint))
        {
            var pain = prospect.PainPoint.ToLowerInvariant();
            query = query.OrderByDescending(s =>
                s.Tags.Count(t => pain.Contains(t.ToLowerInvariant())) +
                s.IdealFor.Count(i => pain.Contains(i.ToLowerInvariant()) || i.ToLowerInvariant().Contains(pain.Split(' ').FirstOrDefault() ?? "___")) +
                (s.Vendor.Equals("AG ONE", StringComparison.OrdinalIgnoreCase) && s.Tags.Any(t => pain.Contains(t.ToLowerInvariant())) ? 8 : 0) +
                (pain.Contains("integrat") && s.Tags.Any(t => t.Contains("integration", StringComparison.OrdinalIgnoreCase)) ? 5 : 0) +
                (pain.Contains("implement") && s.Tags.Any(t => t.Contains("implementation", StringComparison.OrdinalIgnoreCase)) ? 4 : 0) +
                (pain.Contains("license") && s.Tags.Any(t => t.Contains("license", StringComparison.OrdinalIgnoreCase)) ? 3 : 0));
        }
        else if (prospect.Interest is VendorFocus.Salesforce or VendorFocus.Planview)
        {
            var vendor = prospect.Interest == VendorFocus.Salesforce ? "Salesforce" : "Planview";
            query = query
                .OrderByDescending(s => s.Vendor.Equals(vendor, StringComparison.OrdinalIgnoreCase))
                .ThenBy(s => s.ListPriceMonthly);
        }
        else
        {
            query = query
                .OrderByDescending(s => s.Vendor.Equals("AG ONE", StringComparison.OrdinalIgnoreCase))
                .ThenBy(s => s.ListPriceMonthly);
        }

        // Prefer dual-stack bundle when interest is Both.
        if (prospect.Interest == VendorFocus.Both)
        {
            query = query.OrderByDescending(s => s.Tags.Any(t => t.Contains("bundle", StringComparison.OrdinalIgnoreCase)));
        }

        return Task.FromResult<IReadOnlyList<CatalogueSku>>(query.Take(5).ToList());
    }

    public bool IsListedPrice(string skuId, decimal price)
    {
        var sku = _skus.FirstOrDefault(s => s.Id.Equals(skuId, StringComparison.OrdinalIgnoreCase));
        return sku is not null && sku.ListPriceMonthly == price;
    }
}
