using Advisor.Core.Abstractions;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Azure;
using Azure.AI.OpenAI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Advisor.Knowledge.Rag;

public sealed class AzureOpenAiEmbeddingService : IEmbeddingService
{
    private readonly AdvisorOptions _options;
    private readonly ILogger<AzureOpenAiEmbeddingService> _logger;
    private readonly AzureOpenAIClient? _client;

    public AzureOpenAiEmbeddingService(IOptions<AdvisorOptions> options, ILogger<AzureOpenAiEmbeddingService> logger)
    {
        _options = options.Value;
        _logger = logger;
        if (_options.AzureOpenAI.Enabled
            && !string.IsNullOrWhiteSpace(_options.AzureOpenAI.Endpoint)
            && !string.IsNullOrWhiteSpace(_options.AzureOpenAI.ApiKey))
        {
            _client = new AzureOpenAIClient(
                new Uri(_options.AzureOpenAI.Endpoint),
                new AzureKeyCredential(_options.AzureOpenAI.ApiKey));
        }
    }

    public bool IsAvailable => _client is not null && _options.Rag.UseEmbeddingsWhenAvailable;

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        if (_client is null) throw new InvalidOperationException("Azure OpenAI embeddings are not configured.");
        var embeddingClient = _client.GetEmbeddingClient(_options.AzureOpenAI.EmbeddingDeployment);
        var result = await embeddingClient.GenerateEmbeddingAsync(text, cancellationToken: ct);
        return result.Value.ToFloats().ToArray();
    }

    public async Task EmbedChunksAsync(IEnumerable<KnowledgeChunk> chunks, CancellationToken ct = default)
    {
        if (!IsAvailable) return;
        foreach (var chunk in chunks)
        {
            try
            {
                chunk.Embedding = await EmbedAsync(chunk.Text, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to embed chunk {ChunkId}", chunk.ChunkId);
            }
        }
    }
}
