namespace SalesBasic.Core.Sales;

/// <summary>
/// A buyer requirement stays with the chat that uploaded it.
/// </summary>
public static class BuyerRfp
{
    public const string Vendor = "buyer-rfp";
    private static readonly AsyncLocal<string?> Session = new();

    public static string? CurrentSessionId => Session.Value;

    public static IDisposable Use(string? sessionId)
    {
        var previous = Session.Value;
        Session.Value = string.IsNullOrWhiteSpace(sessionId) ? null : sessionId.Trim();
        return new Pop(previous);
    }

    public static string Source(string sessionId, string fileName) =>
        $"buyer-rfp:{sessionId.Trim()}:{Path.GetFileName(fileName)}";

    public static string ContextLine(string sessionId, string fileName) =>
        $"Buyer RFP session: {sessionId.Trim()}. Uploaded requirement: {Path.GetFileName(fileName)}. Answer from that file and the marketplace notes.";

    public static string? SessionFromContext(string? buyerContext)
    {
        const string marker = "Buyer RFP session: ";
        if (string.IsNullOrWhiteSpace(buyerContext))
        {
            return null;
        }

        var start = buyerContext.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        var rest = buyerContext[(start + marker.Length)..];
        var end = rest.IndexOfAny(['.', '\r', '\n', ' ']);
        var id = (end < 0 ? rest : rest[..end]).Trim();
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }

    public static bool IsBuyerUpload(string? vendor, string? source) =>
        string.Equals(vendor, Vendor, StringComparison.OrdinalIgnoreCase)
        || (source ?? string.Empty).StartsWith("buyer-rfp:", StringComparison.OrdinalIgnoreCase);

    public static bool BelongsTo(string? source, string? sessionId) =>
        !string.IsNullOrWhiteSpace(sessionId)
        && (source ?? string.Empty).StartsWith($"buyer-rfp:{sessionId.Trim()}:", StringComparison.OrdinalIgnoreCase);

    public static bool Visible(string? vendor, string? source, string? sessionId)
    {
        if (!IsBuyerUpload(vendor, source))
        {
            return true;
        }

        return BelongsTo(source, sessionId);
    }

    public static bool Mentions(string? text)
    {
        var lower = (text ?? string.Empty).ToLowerInvariant();
        return lower.Contains("rfp")
               || lower.Contains("requirement")
               || lower.Contains("buyer guide")
               || lower.Contains("upload")
               || lower.Contains("tender")
               || lower.Contains("proposal request");
    }

    public static bool ClearlyOffTopic(string? text)
    {
        var lower = (text ?? string.Empty).ToLowerInvariant();
        return lower.Contains("weather")
               || lower.Contains("poem")
               || lower.Contains("football")
               || lower.Contains("recipe")
               || lower.Contains("movie");
    }

    private sealed class Pop(string? previous) : IDisposable
    {
        public void Dispose() => Session.Value = previous;
    }
}
