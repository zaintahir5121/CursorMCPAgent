using System.ClientModel;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Azure.AI.OpenAI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI.Chat;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Ai;

public sealed class AzureOpenAiClient
{
    private readonly SalesBasicOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AzureOpenAiClient> _logger;
    private readonly AzureOpenAIClient? _client;
    private readonly ConcurrentDictionary<string, (float[] Vector, DateTime At)> _embedCache = new();

    public AzureOpenAiClient(IOptions<SalesBasicOptions> options, IHttpClientFactory httpClientFactory, ILogger<AzureOpenAiClient> logger)
    {
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        if (_options.HasAzureOpenAi)
        {
            _client = new AzureOpenAIClient(new Uri(_options.EffectiveOpenAiEndpoint), new ApiKeyCredential(_options.AzureOpenAiApiKey));
        }
    }

    public bool IsConfigured => _client is not null;

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        if (_client is null)
        {
            return LocalHashEmbedding(text, Math.Min(_options.EmbeddingDimensions, 256));
        }

        if (_embedCache.TryGetValue(text, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(10))
        {
            return cached.Vector;
        }

        try
        {
            var embeddingClient = _client.GetEmbeddingClient(_options.EmbeddingDeployment);
            var result = await embeddingClient.GenerateEmbeddingAsync(text, cancellationToken: ct);
            var vector = result.Value.ToFloats().ToArray();
            if (_embedCache.Count > 64)
            {
                _embedCache.Clear();
            }

            _embedCache[text] = (vector, DateTime.UtcNow);
            return vector;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Embedding call failed; using local hash embedding fallback");
            return LocalHashEmbedding(text, Math.Min(_options.EmbeddingDimensions, 256));
        }
    }

    public async Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken ct = default, int maxOutputTokens = 220)
    {
        if (_client is null)
        {
            return string.Empty;
        }

        try
        {
            var chat = _client.GetChatClient(_options.EffectiveChatDeployment);
            var options = new ChatCompletionOptions
            {
                MaxOutputTokenCount = Math.Clamp(maxOutputTokens, 80, 800),
                Temperature = 0.3f
            };
            var completion = await chat.CompleteChatAsync(
            [
                new SystemChatMessage(systemPrompt),
                new UserChatMessage(userPrompt)
            ], options, ct);
            return completion.Value.Content.Count > 0 ? completion.Value.Content[0].Text : string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Chat completion failed");
            return string.Empty;
        }
    }

    public async Task<string> ChatStreamAsync(
        string systemPrompt,
        string userPrompt,
        Func<string, Task> onToken,
        CancellationToken ct = default,
        int maxOutputTokens = 220)
    {
        if (_client is null)
        {
            return string.Empty;
        }

        try
        {
            var chat = _client.GetChatClient(_options.EffectiveChatDeployment);
            var options = new ChatCompletionOptions
            {
                MaxOutputTokenCount = Math.Clamp(maxOutputTokens, 80, 800),
                Temperature = 0.3f
            };
            var text = new StringBuilder();
            await foreach (var update in chat.CompleteChatStreamingAsync(
            [
                new SystemChatMessage(systemPrompt),
                new UserChatMessage(userPrompt)
            ], options, ct))
            {
                foreach (var part in update.ContentUpdate)
                {
                    if (string.IsNullOrEmpty(part.Text))
                    {
                        continue;
                    }

                    text.Append(part.Text);
                    await onToken(part.Text);
                }
            }

            return text.ToString();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Streaming chat completion failed");
            return string.Empty;
        }
    }

    public async Task EnsureSearchIndexAsync(CancellationToken ct = default)
    {
        if (!_options.HasAzureSearch)
        {
            return;
        }

        var client = _httpClientFactory.CreateClient(nameof(AzureOpenAiClient));
        var url = $"{_options.AzureSearchEndpoint.TrimEnd('/')}/indexes/{_options.AzureSearchIndexName}?api-version=2024-07-01";
        using var get = new HttpRequestMessage(HttpMethod.Get, url);
        get.Headers.Add("api-key", _options.AzureSearchApiKey);
        var existing = await client.SendAsync(get, ct);
        if (existing.IsSuccessStatusCode)
        {
            return;
        }

        var dims = _options.EmbeddingDimensions;
        var body = new
        {
            name = _options.AzureSearchIndexName,
            fields = new object[]
            {
                new { name = "id", type = "Edm.String", key = true, filterable = true },
                new { name = "documentId", type = "Edm.String", filterable = true },
                new { name = "title", type = "Edm.String", searchable = true },
                new { name = "vendor", type = "Edm.String", filterable = true, facetable = true },
                new { name = "content", type = "Edm.String", searchable = true },
                new { name = "source", type = "Edm.String" },
                new { name = "fileName", type = "Edm.String", filterable = true },
                new { name = "chunkIndex", type = "Edm.Int32", filterable = true },
                new
                {
                    name = "contentVector",
                    type = "Collection(Edm.Single)",
                    searchable = true,
                    dimensions = dims,
                    vectorSearchProfile = "default-profile"
                }
            },
            vectorSearch = new
            {
                algorithms = new[] { new { name = "default-hnsw", kind = "hnsw" } },
                profiles = new[] { new { name = "default-profile", algorithm = "default-hnsw" } }
            }
        };

        using var put = new HttpRequestMessage(HttpMethod.Put, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        put.Headers.Add("api-key", _options.AzureSearchApiKey);
        var created = await client.SendAsync(put, ct);
        created.EnsureSuccessStatusCode();
        _logger.LogInformation("Created Azure AI Search index {Index}", _options.AzureSearchIndexName);
    }

    public static float[] LocalHashEmbedding(string text, int dims)
    {
        var vector = new float[dims];
        var tokens = text.ToLowerInvariant().Split([' ', '\n', '\t', ',', '.', '?', '!'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var token in tokens)
        {
            var hash = token.GetHashCode();
            var idx = Math.Abs(hash) % dims;
            vector[idx] += 1f;
            vector[(idx + 7) % dims] += 0.5f;
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm > 0)
        {
            for (var i = 0; i < vector.Length; i++)
            {
                vector[i] /= norm;
            }
        }

        return vector;
    }

    public static float Cosine(float[] a, float[] b)
    {
        var n = Math.Min(a.Length, b.Length);
        float dot = 0, na = 0, nb = 0;
        for (var i = 0; i < n; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }

        var denom = MathF.Sqrt(na) * MathF.Sqrt(nb);
        return denom <= 0 ? 0 : dot / denom;
    }
}
