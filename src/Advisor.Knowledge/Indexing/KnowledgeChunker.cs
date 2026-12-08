using System.Security.Cryptography;
using System.Text;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Microsoft.Extensions.Options;

namespace Advisor.Knowledge.Indexing;

public sealed class KnowledgeChunker
{
    private readonly RagOptions _rag;

    public KnowledgeChunker(IOptions<AdvisorOptions> options)
    {
        _rag = options.Value.Rag;
    }

    public List<KnowledgeChunk> BuildChunks(ProductRecord product)
    {
        var sections = new List<(string Title, string Text)>
        {
            ("Overview", $"{product.Name}. {product.Summary}. Category: {product.Category}. Licensing model: {product.LicensingModel}."),
            ("Best for", string.Join("; ", product.BestFor)),
            ("Not ideal for", string.Join("; ", product.NotIdealFor)),
            ("License roles or tiers", string.Join(" | ", product.RolesOrTiers.Select(r => $"{r.Name}: {r.WhenToUse}"))),
            ("Add-ons", string.Join("; ", product.AddOns)),
            ("Tips", string.Join("; ", product.Tips)),
            ("Keywords", string.Join(", ", product.Keywords))
        };

        var chunks = new List<KnowledgeChunk>();
        foreach (var (title, text) in sections)
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            foreach (var part in Split(text, _rag.MaxChunkChars))
            {
                var body = $"{product.Name} — {title}: {part}";
                chunks.Add(new KnowledgeChunk
                {
                    ChunkId = HashId($"{product.Id}:{title}:{part}"),
                    ProductId = product.Id,
                    Domain = product.Domain,
                    Title = $"{product.Name} / {title}",
                    Text = body,
                    Source = product.SourceUrls.FirstOrDefault() ?? $"kb://{product.Domain.ToString().ToLowerInvariant()}/{product.Id}"
                });
            }
        }

        return chunks;
    }

    public List<KnowledgeChunk> BuildDocumentChunks(ProductDomain domain, string sourceName, string content)
    {
        var chunks = new List<KnowledgeChunk>();
        var paragraphs = content
            .Replace("\r\n", "\n")
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var idx = 0;
        foreach (var para in paragraphs)
        {
            foreach (var part in Split(para, _rag.MaxChunkChars))
            {
                idx++;
                chunks.Add(new KnowledgeChunk
                {
                    ChunkId = HashId($"{domain}:{sourceName}:{idx}:{part}"),
                    ProductId = $"doc:{Path.GetFileNameWithoutExtension(sourceName)}",
                    Domain = domain,
                    Title = $"{sourceName} #{idx}",
                    Text = part,
                    Source = sourceName
                });
            }
        }

        return chunks;
    }

    private static IEnumerable<string> Split(string text, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            yield return text.Trim();
            yield break;
        }

        for (var i = 0; i < text.Length; i += maxChars)
        {
            var len = Math.Min(maxChars, text.Length - i);
            yield return text.Substring(i, len).Trim();
        }
    }

    private static string HashId(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
