using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SalesBasic.Core.Calendar;

public sealed record CalendlyInvitee(
    string Event,
    string? SessionId,
    string? Email,
    string? Name,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    string? EventName,
    string? EventUri);

/// <summary>
/// Calendly scheduling links and webhook checks. A public scheduling URL is enough;
/// the API token only creates a one-time link when it is set.
/// </summary>
public static class CalendlyLinks
{
    public static string? WithGuest(string? schedulingUrl, string? name, string? email, string? company, string sessionId)
    {
        if (string.IsNullOrWhiteSpace(schedulingUrl) || string.IsNullOrWhiteSpace(sessionId))
        {
            return null;
        }

        if (!Uri.TryCreate(schedulingUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (uri.Scheme is not ("https" or "http"))
        {
            return null;
        }

        var pairs = Parse(uri.Query);
        Set(pairs, "utm_source", "salesbasic");
        Set(pairs, "utm_content", sessionId);
        if (!string.IsNullOrWhiteSpace(name)) Set(pairs, "name", name.Trim());
        if (!string.IsNullOrWhiteSpace(email)) Set(pairs, "email", email.Trim());
        if (!string.IsNullOrWhiteSpace(company)) Set(pairs, "utm_campaign", company.Trim());

        var query = string.Join("&", pairs.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
        return $"{uri.GetLeftPart(UriPartial.Path)}?{query}";
    }

    public static bool SignatureValid(string? header, string body, string? signingKey, DateTimeOffset now, TimeSpan? tolerance = null)
    {
        if (string.IsNullOrWhiteSpace(signingKey) || string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        string? timestamp = null;
        string? signature = null;
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var split = part.IndexOf('=');
            if (split <= 0) continue;
            var key = part[..split];
            var value = part[(split + 1)..];
            if (key == "t") timestamp = value;
            if (key == "v1") signature = value;
        }

        if (timestamp is null || signature is null || !long.TryParse(timestamp, out var unix))
        {
            return false;
        }

        var stamped = DateTimeOffset.FromUnixTimeSeconds(unix);
        var window = tolerance ?? TimeSpan.FromMinutes(3);
        if (now - stamped > window || stamped - now > TimeSpan.FromMinutes(1))
        {
            return false;
        }

        var expected = Sign($"{timestamp}.{body}", signingKey);
        var given = signature.Trim().ToLowerInvariant();
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var givenBytes = Encoding.UTF8.GetBytes(given);
        return expectedBytes.Length == givenBytes.Length
               && CryptographicOperations.FixedTimeEquals(expectedBytes, givenBytes);
    }

    public static string Sign(string payload, string signingKey)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }

    public static CalendlyInvitee? ReadInvitee(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var eventName = Text(root, "event") ?? "";
            if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? sessionId = null;
            if (payload.TryGetProperty("tracking", out var tracking) && tracking.ValueKind == JsonValueKind.Object)
            {
                sessionId = Text(tracking, "utm_content");
            }

            DateTimeOffset? start = null;
            DateTimeOffset? end = null;
            string? title = null;
            string? eventUri = null;
            if (payload.TryGetProperty("scheduled_event", out var scheduled))
            {
                if (scheduled.ValueKind == JsonValueKind.Object)
                {
                    start = Time(scheduled, "start_time");
                    end = Time(scheduled, "end_time");
                    title = Text(scheduled, "name");
                    eventUri = Text(scheduled, "uri");
                }
                else if (scheduled.ValueKind == JsonValueKind.String)
                {
                    eventUri = scheduled.GetString();
                }
            }

            eventUri ??= Text(payload, "uri");
            return new CalendlyInvitee(eventName, sessionId, Text(payload, "email"), Text(payload, "name"), start, end, title, eventUri);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<KeyValuePair<string, string>> Parse(string query)
    {
        var list = new List<KeyValuePair<string, string>>();
        var raw = query.TrimStart('?');
        if (raw.Length == 0) return list;
        foreach (var part in raw.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = part.IndexOf('=');
            var key = Uri.UnescapeDataString(split < 0 ? part : part[..split]);
            var value = split < 0 ? "" : Uri.UnescapeDataString(part[(split + 1)..]);
            list.Add(new KeyValuePair<string, string>(key, value));
        }

        return list;
    }

    private static void Set(List<KeyValuePair<string, string>> pairs, string key, string value)
    {
        pairs.RemoveAll(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        pairs.Add(new KeyValuePair<string, string>(key, value));
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static DateTimeOffset? Time(JsonElement element, string name)
    {
        var text = Text(element, name);
        return DateTimeOffset.TryParse(text, out var parsed) ? parsed : null;
    }
}
