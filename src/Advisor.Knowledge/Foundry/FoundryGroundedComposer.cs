using System.Text;
using System.Text.Json;
using Advisor.Core.Abstractions;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Azure;
using Azure.AI.OpenAI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI.Chat;

namespace Advisor.Knowledge.Foundry;

/// <summary>
/// Grounds the recommendation in retrieved chunks using an Azure OpenAI deployment
/// from Microsoft Foundry. The deterministic card remains the fallback.
/// </summary>
public sealed class FoundryGroundedComposer : IGroundedComposer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly AdvisorOptions _options;
    private readonly ILogger<FoundryGroundedComposer> _logger;
    private readonly AzureOpenAIClient? _client;

    public FoundryGroundedComposer(IOptions<AdvisorOptions> options, ILogger<FoundryGroundedComposer> logger)
    {
        _options = options.Value;
        _logger = logger;
        if (_options.AzureOpenAI.Enabled
            && !string.IsNullOrWhiteSpace(_options.AzureOpenAI.Endpoint)
            && !string.IsNullOrWhiteSpace(_options.AzureOpenAI.ApiKey))
        {
            _client = new AzureOpenAIClient(new Uri(_options.AzureOpenAI.Endpoint), new AzureKeyCredential(_options.AzureOpenAI.ApiKey));
        }
    }

    public bool IsEnabled => _client is not null;

    public async Task<AdvisorResponse?> TryComposeAsync(
        string userMessage,
        ProductDomain domain,
        IReadOnlyList<RetrievalHit> hits,
        AdvisorResponse deterministic,
        CancellationToken ct = default)
    {
        if (_client is null || hits.Count == 0) return null;

        var context = new StringBuilder();
        foreach (var hit in hits.Take(6))
        {
            context.AppendLine($"- productId={hit.Chunk.ProductId}; title={hit.Chunk.Title}; source={hit.Chunk.Source}");
            context.AppendLine(hit.Chunk.Text);
            context.AppendLine();
        }

        var system = """
            You are AGONEAdvisor, a product and license advisor for Planview and Salesforce.
            Use ONLY the retrieved knowledge. Do not invent list prices.
            Reply with a single JSON object and no markdown. Required fields:
            type ("recommendation"), domain, confidence (high|medium|low), summary,
            primary { productId, productName, why, licenseGuidance { model, recommendation, rolesOrTiers[{name,whenToUse}] } },
            addons[{productName,why}], tips (1-4 strings), citations[{title,url}].
            productId MUST be one of the retrieved productId values.
            """;

        var user = $"Domain: {domain}\nCustomer need: {userMessage}\n\nRetrieved knowledge:\n{context}";
        try
        {
            var chat = _client.GetChatClient(_options.AzureOpenAI.ChatDeployment);
            var completion = await chat.CompleteChatAsync(
            [
                new SystemChatMessage(system),
                new UserChatMessage(user)
            ], cancellationToken: ct);

            var text = completion.Value.Content.Count > 0 ? completion.Value.Content[0].Text : string.Empty;
            var json = ExtractJson(text);
            var composed = JsonSerializer.Deserialize<AdvisorResponse>(json, JsonOptions);
            if (composed?.Primary is null || string.IsNullOrWhiteSpace(composed.Primary.ProductId)) return null;

            var allowed = hits.Select(h => h.Chunk.ProductId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!allowed.Contains(composed.Primary.ProductId))
            {
                _logger.LogWarning("Foundry returned product {Id} outside retrieval set; keeping deterministic card.", composed.Primary.ProductId);
                return null;
            }

            composed.Type = "recommendation";
            composed.Domain = domain.ToString().ToLowerInvariant();
            composed.SessionId = deterministic.SessionId;
            composed.SalesHandoff = deterministic.SalesHandoff;
            composed.Retrieved = deterministic.Retrieved;
            composed.Channel = deterministic.Channel;
            composed.Engine = "foundry-openai";
            composed.RetrievalBackend = deterministic.RetrievalBackend;
            composed.Disclaimer = deterministic.Disclaimer;
            if (composed.Citations.Count == 0) composed.Citations = deterministic.Citations;
            if (composed.Tips.Count == 0) composed.Tips = deterministic.Tips;
            return composed;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Foundry grounded compose failed; using deterministic advisor.");
            return null;
        }
    }

    private static string ExtractJson(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && end > start) return text[start..(end + 1)];
        return text;
    }
}
