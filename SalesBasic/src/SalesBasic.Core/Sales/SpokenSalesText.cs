using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SalesBasic.Core.Sales;

/// <summary>Turns a chat reply into words a neural voice can say cleanly.</summary>
public static class SpokenSalesText
{
    private static readonly Regex MarkdownLink = new(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    public static string ForSpeech(string? text, int maxChars = 1200)
    {
        var plain = text ?? string.Empty;
        plain = MarkdownLink.Replace(plain, "$1");
        plain = plain.Replace("**", "").Replace("__", "").Replace("`", "").Replace("#", "");
        plain = plain.Replace("AG ONE", "A G One", StringComparison.OrdinalIgnoreCase);
        plain = plain.Replace("Avantra", "Avantra", StringComparison.Ordinal);
        plain = Spaces.Replace(plain.Replace('\n', ' ').Replace('\r', ' '), " ").Trim();
        if (plain.Length <= maxChars)
        {
            return plain;
        }

        var cut = plain.LastIndexOfAny(['.', '!', '?'], Math.Min(maxChars, plain.Length) - 1);
        return cut >= 40 ? plain[..(cut + 1)].Trim() : plain[..maxChars].Trim();
    }

    public static string ToSsml(string text, string voice, bool friendlyStyle, string locale = "en-US")
    {
        var spoken = WebUtility.HtmlEncode(ForSpeech(text));
        var safeVoice = WebUtility.HtmlEncode(voice);
        var safeLocale = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(locale) ? "en-US" : locale);
        var hd = voice.Contains(':', StringComparison.Ordinal);
        var body = friendlyStyle && !hd
            ? $"<mstts:express-as style=\"friendly\"><prosody rate=\"-4%\">{spoken}</prosody></mstts:express-as>"
            : $"<prosody rate=\"-4%\">{spoken}</prosody>";
        return $"<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xmlns:mstts=\"https://www.w3.org/2001/mstts\" xml:lang=\"{safeLocale}\">" +
               $"<voice name=\"{safeVoice}\">{body}</voice></speak>";
    }

    public static string FoundryInstructions() =>
        "Speak as a warm sales agent on a live call. Calm pace, clear consonants, natural pauses at commas and periods. Sound human, not like an announcer.";
}
