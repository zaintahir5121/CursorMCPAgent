using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Turns a sales conversation into durable buyer memory, and turns that memory back into prompt context.
/// </summary>
public static class BuyerConversation
{
    private static readonly Regex EmailRegex = new(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NamePhrase = new(@"\b(?:my name is|i am|i'm|this is)\s+([A-Z][a-z]+(?:\s+[A-Z][a-z]+)?)", RegexOptions.Compiled);
    private static readonly Regex TimelinePhrase = new(@"\b(this quarter|next quarter|this month|next month|this year|asap|urgent|immediately|in \d+ (?:days|weeks|months))\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string KeyFor(ConversationSession session)
    {
        if (!string.IsNullOrWhiteSpace(session.Prospect.Email))
        {
            return "email:" + session.Prospect.Email.Trim().ToLowerInvariant();
        }

        if (!string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return "company:" + session.Prospect.Company.Trim().ToLowerInvariant();
        }

        return "session:" + session.SessionId;
    }

    public static string? EmailKey(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : "email:" + email.Trim().ToLowerInvariant();

    public static void Apply(BuyerMemory memory, ConversationSession session)
    {
        var prospect = session.Prospect;
        prospect.Email ??= memory.Email;
        prospect.FullName ??= memory.FullName;
        prospect.Company ??= memory.Company;
        prospect.Role ??= memory.Role;
        prospect.PainPoint ??= memory.PainPoint;
        prospect.Timeline ??= memory.Timeline;
        prospect.EmployeeCount ??= memory.EmployeeCount;
        if (prospect.Interest == VendorFocus.Unknown && Enum.TryParse<VendorFocus>(memory.Interest, true, out var interest))
        {
            prospect.Interest = interest;
        }
    }

    public static BuyerMemory Capture(BuyerMemory? existing, ConversationSession session)
    {
        var memory = existing ?? new BuyerMemory { MemoryKey = KeyFor(session) };
        memory.MemoryKey = KeyFor(session);
        memory.LastSessionId = session.SessionId;
        memory.UpdatedAt = DateTimeOffset.UtcNow;

        var prospect = session.Prospect;
        memory.Email = First(prospect.Email, memory.Email);
        memory.FullName = First(prospect.FullName, memory.FullName);
        memory.Company = First(prospect.Company, memory.Company);
        memory.Role = First(prospect.Role, memory.Role);
        memory.PainPoint = First(prospect.PainPoint, memory.PainPoint);
        memory.Timeline = First(prospect.Timeline, memory.Timeline);
        memory.EmployeeCount = prospect.EmployeeCount ?? memory.EmployeeCount;
        if (prospect.Interest != VendorFocus.Unknown)
        {
            memory.Interest = prospect.Interest.ToString();
        }

        foreach (var message in session.Messages.Where(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase)))
        {
            Absorb(memory, message.Content);
        }

        memory.Summary = BuildSummary(memory);
        return memory;
    }

    public static string PromptContext(ConversationSession session, BuyerMemory? memory)
    {
        var text = new StringBuilder();
        var spoken = string.Equals(session.Metadata.GetValueOrDefault("channel"), "voice", StringComparison.OrdinalIgnoreCase);
        if (spoken)
        {
            text.AppendLine("This is a spoken turn. Answer in one or two natural sentences a person can say out loud.");
        }

        var language = session.Metadata.GetValueOrDefault("language");
        if (!string.IsNullOrWhiteSpace(language))
        {
            text.AppendLine("Language: " + language);
            text.AppendLine("Language note: " + ConversationLanguage.ReplyInstruction(language));
        }

        text.AppendLine("Remembered buyer facts. Use them. Do not ask again for a fact that is already here.");
        AppendFact(text, "Name", session.Prospect.FullName ?? memory?.FullName);
        AppendFact(text, "Email", session.Prospect.Email ?? memory?.Email);
        AppendFact(text, "Company", session.Prospect.Company ?? memory?.Company);
        AppendFact(text, "Role", session.Prospect.Role ?? memory?.Role);
        AppendFact(text, "People", (session.Prospect.EmployeeCount ?? memory?.EmployeeCount)?.ToString());
        AppendFact(text, "Interest", session.Prospect.Interest == VendorFocus.Unknown ? memory?.Interest : session.Prospect.Interest.ToString());
        AppendFact(text, "Pain", session.Prospect.PainPoint ?? memory?.PainPoint);
        AppendFact(text, "Timeline", session.Prospect.Timeline ?? memory?.Timeline);
        AppendFact(text, "Objection", memory?.LastObjection);
        if (!string.IsNullOrWhiteSpace(memory?.Summary))
        {
            text.AppendLine("Summary: " + memory.Summary);
        }

        foreach (var fact in (memory?.Facts ?? []).TakeLast(8))
        {
            text.AppendLine("Fact: " + fact);
        }

        var recent = session.Messages
            .Where(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))
            .TakeLast(8)
            .ToList();
        if (recent.Count > 0)
        {
            text.AppendLine("Recent buyer turns:");
            foreach (var message in recent)
            {
                text.AppendLine("Buyer: " + Trim(message.Content, 280));
            }
        }

        var survey = session.Metadata.GetValueOrDefault("survey-context");
        if (!string.IsNullOrWhiteSpace(survey))
        {
            text.AppendLine(survey);
        }

        var rfpFile = session.Metadata.GetValueOrDefault("rfp-file");
        if (!string.IsNullOrWhiteSpace(rfpFile))
        {
            text.AppendLine(BuyerRfp.ContextLine(session.SessionId, rfpFile));
        }

        return text.ToString().Trim();
    }

    public static string ReturningGreeting(BuyerMemory memory, string companyName)
    {
        var who = string.IsNullOrWhiteSpace(memory.FullName) ? "there" : memory.FullName.Split(' ')[0];
        var bits = new List<string>();
        if (!string.IsNullOrWhiteSpace(memory.Company))
        {
            bits.Add(memory.Company);
        }

        if (!string.IsNullOrWhiteSpace(memory.PainPoint))
        {
            bits.Add(memory.PainPoint);
        }
        else if (!string.IsNullOrWhiteSpace(memory.Interest) && memory.Interest != "Unknown")
        {
            bits.Add(memory.Interest);
        }

        _ = companyName;
        var remembered = bits.Count == 0
            ? string.Empty
            : " I remember " + string.Join(" — ", bits) + ".";
        return $"Hello {who}, welcome back.{remembered} How may I help with the marketplace, Planview, or Salesforce?";
    }

    private static void Absorb(BuyerMemory memory, string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        var text = content.Trim();
        var email = EmailRegex.Match(text);
        if (email.Success)
        {
            memory.Email ??= email.Value.ToLowerInvariant();
        }

        var name = NamePhrase.Match(text);
        if (name.Success)
        {
            memory.FullName ??= name.Groups[1].Value.Trim();
        }

        var timeline = TimelinePhrase.Match(text);
        if (timeline.Success)
        {
            memory.Timeline = timeline.Value;
        }

        var lower = text.ToLowerInvariant();
        if (ContainsAny(lower, "too expensive", "no budget", "not now", "already have", "too late", "not a priority"))
        {
            memory.LastObjection = Trim(text, 180);
        }

        if (memory.PainPoint is null && ContainsAny(lower, "struggle", "problem", "pain", "can't", "cannot", "losing", "slow", "manual", "forecast"))
        {
            memory.PainPoint = Trim(text, 180);
        }

        Remember(memory.Facts, Trim(text, 180), 24);
        if (text.Contains('?') || lower.StartsWith("what ") || lower.StartsWith("how ") || lower.StartsWith("why "))
        {
            Remember(memory.Questions, Trim(text, 180), 16);
        }
    }

    private static string BuildSummary(BuyerMemory memory)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(memory.FullName)) parts.Add(memory.FullName);
        if (!string.IsNullOrWhiteSpace(memory.Company)) parts.Add(memory.Company);
        if (memory.EmployeeCount is { } count) parts.Add(count + " people");
        if (!string.IsNullOrWhiteSpace(memory.Interest) && memory.Interest != "Unknown") parts.Add("interested in " + memory.Interest);
        if (!string.IsNullOrWhiteSpace(memory.PainPoint)) parts.Add("pain: " + memory.PainPoint);
        if (!string.IsNullOrWhiteSpace(memory.Timeline)) parts.Add("timeline: " + memory.Timeline);
        if (!string.IsNullOrWhiteSpace(memory.LastObjection)) parts.Add("objection: " + memory.LastObjection);
        if (memory.Questions.Count > 0) parts.Add("asked: " + memory.Questions[^1]);
        return string.Join(". ", parts);
    }

    private static void Remember(List<string> items, string value, int cap)
    {
        if (items.Any(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        items.Add(value);
        if (items.Count > cap)
        {
            items.RemoveRange(0, items.Count - cap);
        }
    }

    private static void AppendFact(StringBuilder text, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            text.AppendLine($"{label}: {value.Trim()}");
        }
    }

    private static string? First(string? preferred, string? fallback) =>
        string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();

    private static bool ContainsAny(string text, params string[] needles) =>
        needles.Any(text.Contains);

    private static string Trim(string value, int max)
    {
        var flat = string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return flat.Length <= max ? flat : flat[..max].TrimEnd() + "…";
    }
}
