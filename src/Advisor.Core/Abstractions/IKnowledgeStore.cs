using Advisor.Core.Models;

namespace Advisor.Core.Abstractions;

public interface IKnowledgeStore
{
    KnowledgeStats GetStats();
    PlanviewDiscoveryRules? GetPlanviewDiscovery();
    IReadOnlyList<ProductRecord> GetProducts(ProductDomain? domain = null);
    ProductRecord? GetProduct(string productId);
    IReadOnlyList<KnowledgeChunk> GetChunks(ProductDomain? domain = null);
    Task ReloadAsync(CancellationToken ct = default);
    Task UpsertProductAsync(ProductRecord product, CancellationToken ct = default);
    Task DeleteProductAsync(string productId, CancellationToken ct = default);
    Task ImportCatalogAsync(KnowledgeCatalogDocument catalog, bool replaceDomain, CancellationToken ct = default);
    Task ImportRawDocumentsAsync(ProductDomain domain, string sourceName, string content, CancellationToken ct = default);
}
