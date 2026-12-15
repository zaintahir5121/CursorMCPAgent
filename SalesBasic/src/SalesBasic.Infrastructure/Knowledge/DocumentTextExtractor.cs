using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;

namespace SalesBasic.Infrastructure.Knowledge;

public static class DocumentTextExtractor
{
    public static string Extract(Stream content, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".pdf" => ExtractPdf(content),
            ".docx" => ExtractDocx(content),
            ".txt" or ".md" or ".markdown" or ".csv" => ExtractPlain(content),
            _ => ExtractPlain(content)
        };
    }

    public static IReadOnlyList<string> Chunk(string text, int maxChars = 1200, int overlap = 150)
    {
        var normalized = text.Replace("\r\n", "\n").Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return [];
        }

        var chunks = new List<string>();
        var i = 0;
        while (i < normalized.Length)
        {
            var len = Math.Min(maxChars, normalized.Length - i);
            var end = i + len;
            if (end < normalized.Length)
            {
                var breakAt = normalized.LastIndexOf('\n', end - 1, Math.Min(200, end - i));
                if (breakAt <= i)
                {
                    breakAt = normalized.LastIndexOf(' ', end - 1, Math.Min(120, end - i));
                }

                if (breakAt > i)
                {
                    end = breakAt;
                }
            }

            var piece = normalized[i..end].Trim();
            if (piece.Length > 40)
            {
                chunks.Add(piece);
            }

            if (end >= normalized.Length)
            {
                break;
            }

            i = Math.Max(end - overlap, i + 1);
        }

        return chunks;
    }

    private static string ExtractPdf(Stream content)
    {
        using var ms = new MemoryStream();
        content.CopyTo(ms);
        ms.Position = 0;
        using var doc = PdfDocument.Open(ms);
        return string.Join("\n\n", doc.GetPages().Select(p => p.Text));
    }

    private static string ExtractDocx(Stream content)
    {
        using var ms = new MemoryStream();
        content.CopyTo(ms);
        ms.Position = 0;
        using var word = WordprocessingDocument.Open(ms, false);
        var body = word.MainDocumentPart?.Document.Body;
        if (body is null)
        {
            return string.Empty;
        }

        return string.Join("\n", body.Descendants<Text>().Select(t => t.Text));
    }

    private static string ExtractPlain(Stream content)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        return reader.ReadToEnd();
    }
}
