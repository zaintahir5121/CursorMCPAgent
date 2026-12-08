using Advisor.Core.Models;

namespace Advisor.Core.Abstractions;

/// <summary>
/// Optional Foundry / Azure OpenAI grounded generation over retrieved chunks.
/// Returns null when disabled or when the model output cannot be trusted.
/// </summary>
public interface IGroundedComposer
{
    bool IsEnabled { get; }
    Task<AdvisorResponse?> TryComposeAsync(
        string userMessage,
        ProductDomain domain,
        IReadOnlyList<RetrievalHit> hits,
        AdvisorResponse deterministic,
        CancellationToken ct = default);
}
