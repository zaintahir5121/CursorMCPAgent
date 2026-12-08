using Advisor.Core.Models;

namespace Advisor.Core.Abstractions;

public interface IRagRetriever
{
    Task<IReadOnlyList<RetrievalHit>> RetrieveAsync(
        string query,
        ProductDomain? domain,
        int topK,
        CancellationToken ct = default);
}
