using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Bot-to-human handoff from the Sales Basic chat to a person in Microsoft Teams.
/// The packet follows the Bot Framework handoff idea: context plus transcript.
/// The Teams agent can then start the voice call.
/// </summary>
public static class TeamsEscalation
{
    public const string InitiateEvent = "handoff.initiate";

    private static readonly Regex Phone = new(
        @"(?<!\d)(\+?\d[\d\s().-]{7,}\d)(?!\d)",
        RegexOptions.Compiled);

    public static bool WantsHuman(string? message)
    {
        var lower = (message ?? string.Empty).ToLowerInvariant();
        return lower.Contains("speak to a human")
               || lower.Contains("talk to a human")
               || lower.Contains("talk to a person")
               || lower.Contains("speak to a person")
               || lower.Contains("connect to the person")
               || lower.Contains("connect me to a person")
               || lower.Contains("connect to a person")
               || lower.Contains("connect to the team")
               || lower.Contains("connect me to the team")
               || lower.Contains("connect me with the team")
               || lower.Contains("connect to team")
               || lower.Contains("talk to the team")
               || lower.Contains("speak to the team")
               || lower.Contains("human agent")
               || lower.Contains("real person")
               || lower.Contains("live agent")
               || WantsVoiceCall(message);
    }

    public static bool WantsVoiceCall(string? message)
    {
        var lower = (message ?? string.Empty).ToLowerInvariant();
        return lower.Contains("call me")
               || lower.Contains("phone me")
               || lower.Contains("voice call")
               || lower.Contains("call the buyer")
               || lower.Contains("ring me");
    }

    public static string? FindPhone(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = Phone.Match(text);
        if (!match.Success)
        {
            return null;
        }

        var digits = new string(match.Groups[1].Value.Where(ch => char.IsDigit(ch) || ch == '+').ToArray());
        var digitCount = digits.Count(char.IsDigit);
        return digitCount is >= 8 and <= 15 ? digits : null;
    }

    /// <summary>
    /// Teams deep link that lets the agent start an audio call to the buyer's phone.
    /// PSTN participants use the 4: prefix.
    /// </summary>
    public static string? TeamsCallUrl(string? phone)
    {
        var normalized = FindPhone(phone) ?? phone?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        var digits = new string(normalized.Where(ch => char.IsDigit(ch) || ch == '+').ToArray());
        if (digits.Count(char.IsDigit) < 8)
        {
            return null;
        }

        return "https://teams.microsoft.com/l/call/0/0?users=" + Uri.EscapeDataString("4:" + digits);
    }

    public static string Transcript(IEnumerable<ChatMessage> messages, int take = 12)
    {
        var lines = messages
            .Where(message => !string.IsNullOrWhiteSpace(message.Content))
            .TakeLast(take)
            .Select(message =>
            {
                var who = string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase) ? "Buyer" : "Sales Basic";
                var text = message.Content.Replace('\n', ' ').Trim();
                if (text.Length > 220)
                {
                    text = text[..220].TrimEnd() + "…";
                }

                return who + ": " + text;
            });
        return string.Join("\n", lines);
    }

    public static object Card(HandoffPacket packet, string handoffPageUrl, bool teamsConfigured)
    {
        var phone = packet.Prospect.Phone;
        var callUrl = TeamsCallUrl(phone);
        var body = new List<object>
        {
            new { type = "TextBlock", weight = "Bolder", size = "Medium", text = "Sales Basic handoff to a person" },
            new { type = "TextBlock", text = packet.Slack?.Title ?? packet.Prospect.Company ?? "Inbound buyer", wrap = true },
            new { type = "TextBlock", text = packet.Slack?.Body ?? packet.Summary, wrap = true },
            new { type = "TextBlock", text = "Transcript", weight = "Bolder", spacing = "Medium" },
            new { type = "TextBlock", text = string.IsNullOrWhiteSpace(packet.TranscriptMarkdown) ? "No transcript." : packet.TranscriptMarkdown, wrap = true },
            new
            {
                type = "TextBlock",
                text = string.IsNullOrWhiteSpace(phone)
                    ? "No phone number yet. Ask the buyer before calling."
                    : $"Buyer phone: {phone}. Open the call in Teams to speak with them.",
                wrap = true
            },
            new
            {
                type = "TextBlock",
                text = teamsConfigured
                    ? "Event: " + InitiateEvent
                    : "Event: " + InitiateEvent + ". Teams webhook is not connected. This card is saved for the sales desk.",
                wrap = true,
                isSubtle = true
            }
        };

        var actions = new List<object>
        {
            new { type = "Action.OpenUrl", title = "Open handoff brief", url = handoffPageUrl }
        };
        if (!string.IsNullOrWhiteSpace(callUrl))
        {
            actions.Insert(0, new { type = "Action.OpenUrl", title = "Call buyer in Teams", url = callUrl });
        }

        return new
        {
            type = "message",
            attachments = new[]
            {
                new
                {
                    contentType = "application/vnd.microsoft.card.adaptive",
                    content = new
                    {
                        schema = "http://adaptivecards.io/schemas/adaptive-card.json",
                        type = "AdaptiveCard",
                        version = "1.4",
                        body,
                        actions
                    }
                }
            }
        };
    }

    public static string BuyerReply(HandoffPacket packet, bool teamsDelivered)
    {
        var company = packet.Prospect.Company ?? "your company";
        var text = new StringBuilder();
        text.Append($"I've passed {company} to a sales person in Microsoft Teams, with this conversation.");
        if (!string.IsNullOrWhiteSpace(packet.Prospect.Phone))
        {
            text.Append($" They can call you at {packet.Prospect.Phone}.");
        }
        else
        {
            text.Append(" Share a phone number if you want them to call you.");
        }

        if (!teamsDelivered)
        {
            text.Append(" The Teams channel is not connected yet, so the brief is waiting on the Handoffs page.");
        }

        return text.ToString();
    }
}
