using SalesBasic.Core.Abstractions;

namespace SalesBasic.Infrastructure.Ai;

/// <summary>
/// Writes the short note that follows a spoken sales call.
/// </summary>
public sealed class LlmCallNoteWriter(AzureOpenAiClient ai) : ICallNoteWriter
{
    public async Task<string> WriteAsync(string transcript, string? language, CancellationToken ct = default)
    {
        var text = (transcript ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return "The call ended before a question was asked. Ask about the AG ONE marketplace, Planview, or Salesforce when you are ready.";
        }

        if (!ai.IsConfigured)
        {
            return Fallback(text);
        }

        var note = await ai.ChatAsync(
            """
            You write a short note after a spoken sales call.
            Use two or three complete sentences.
            The first sentence says what the buyer asked.
            The last sentence says the next step.
            Stay on the AG ONE marketplace, Planview, or Salesforce.
            Do not invent a price, a feature, or a meeting that was not discussed.
            Keep the note in the same language as the call.
            """,
            $"Language: {language ?? "en"}\nCall transcript:\n{text}",
            ct,
            180);

        var cleaned = (note ?? string.Empty).Trim();
        return cleaned.Length >= 24 ? cleaned : Fallback(text);
    }

    private static string Fallback(string transcript)
    {
        var buyer = transcript
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(line => line.StartsWith("Buyer:", StringComparison.OrdinalIgnoreCase));
        var asked = string.IsNullOrWhiteSpace(buyer) ? "the AG ONE marketplace" : buyer["Buyer:".Length..].Trim();
        if (asked.Length > 140)
        {
            asked = asked[..140].TrimEnd() + "…";
        }

        return $"The buyer asked about {asked}. The next step is to confirm the requirement and continue with the AG ONE marketplace, Planview, or Salesforce.";
    }
}
