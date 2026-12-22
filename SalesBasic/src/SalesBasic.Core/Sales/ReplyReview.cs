using System.Text.Json;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Decides which replies the model should check, and reads the model's judgement.
/// A corrected reply stays in the same short sales format.
/// </summary>
public static class ReplyReview
{
    private static readonly HashSet<string> ReviewedAgents = new(StringComparer.OrdinalIgnoreCase)
    {
        "knowledge", "recommendation", "licensing", "pitch", "discovery", "sdr", "play"
    };

    public static bool ShouldReview(string? agent, ConversationSession session) =>
        !session.Metadata.ContainsKey("lead-ask")
        && ReviewedAgents.Contains(agent ?? string.Empty);

    public static bool LooksFinished(string? reply)
    {
        var text = (reply ?? string.Empty).Trim();
        return text.Length >= 24
               && (text.EndsWith('.') || text.EndsWith('!') || text.EndsWith('?') || text.EndsWith('۔'));
    }

    public static ReplyJudgement Parse(string? modelText)
    {
        var text = modelText ?? string.Empty;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return new ReplyJudgement(false, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(text[start..(end + 1)]);
            var root = doc.RootElement;
            var makesSense = root.TryGetProperty("makesSense", out var flag) && flag.ValueKind == JsonValueKind.True;
            var reply = root.TryGetProperty("reply", out var replyNode) ? replyNode.GetString() : null;
            return new ReplyJudgement(makesSense, string.IsNullOrWhiteSpace(reply) ? null : reply.Trim());
        }
        catch (JsonException)
        {
            return new ReplyJudgement(false, null);
        }
    }

    public static string ConsistentFallback(string question, string? language)
    {
        var fallback = SalesReplyStyle.FallbackAnswer(question);
        if (!string.Equals(fallback, ConversationGuard.OffTopicReply("en"), StringComparison.Ordinal))
        {
            return fallback;
        }

        return ConversationGuard.OffTopicReply(language ?? "en");
    }
}

public readonly record struct ReplyJudgement(bool MakesSense, string? Reply);
