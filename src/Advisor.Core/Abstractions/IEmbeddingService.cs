using Advisor.Core.Models;

namespace Advisor.Core.Abstractions;

public interface IEmbeddingService
{
    bool IsAvailable { get; }
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);
    Task EmbedChunksAsync(IEnumerable<KnowledgeChunk> chunks, CancellationToken ct = default);
}
