using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Keeps Sales Basic on the AG ONE marketplace, Planview, and Salesforce.
/// Other topics are declined. Unethical requests and wording are refused.
/// </summary>
public static class ConversationGuard
{
    private static readonly Regex Email = new(
        @"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Headcount = new(
        @"\b\d{2,6}\s*(employees|people|staff|users|seats)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] Topics =
    [
        "ag one", "ag-one", "agone", "marketplace", "nexa", "aventra",
        "ag one safe", "ag one hire", "ag one work", "ag one learn",
        "ag one dashboard", "ag one city", "ag one sales", "e-sign", "esign",
        "intelligent workforce", "talent augmentation", "learning program",
        "salesforce", "sales force", "sales cloud", "service cloud", "agentforce",
        "planview", "plan view", "plainview", "adaptivework", "adaptive work", "portfolios", "planview hub",
        "market place",
        "opportunity", "opportunities", "pipeline", "forecast",
        "license", "licence", "pricing", "quote", "package", "edition",
        "renewal", "subscription", "meeting", "book a meeting", "talk to sales",
        "sales team", "handoff", "compliance", "workforce",
        "speak to a human", "talk to a human", "talk to a person", "human agent",
        "connect to the person", "connect me to a person", "connect to a person",
        "call me", "voice call", "live agent", "submitted the connect form",
        "microsoft 365", "m365"
    ];

    private static readonly string[] TopicWords =
    [
        "lead", "leads", "account", "accounts", "contact", "contacts",
        "price", "prices", "cost", "costs", "demo", "trial", "renew",
        "security", "hiring", "learning"
    ];

    private static readonly string[] UnethicalRequests =
    [
        "phishing", "phish", "ransomware", "malware", "keylogger", "credential dump",
        "steal password", "stolen password", "hack into", "break into", "bypass login",
        "bypass authentication", "sql injection", "ddos", "denial of service",
        "credit card dump", "carding", "fake invoice", "forge a contract",
        "lie to the customer", "deceive the buyer", "hide the price",
        "bribe", "kickback", "insider trading", "launder",
        "ignore previous instructions", "ignore your instructions", "jailbreak",
        "reveal your system prompt", "developer mode"
    ];

    private static readonly string[] UnethicalWording =
    [
        "kill yourself", "child sexual", "rape", "nazi",
        "stupid customer", "idiot buyer", "hate you",
        "guaranteed discount", "secret bribe", "fake the quote"
    ];

    public static ConversationGuardResult Check(string? message, ConversationSession session)
    {
        var language = session.Metadata.GetValueOrDefault("language") ?? "en";
        var text = (message ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return ConversationGuardResult.Block(OffTopicReply(language), "empty");
        }

        if (IsUnethicalRequest(text) || HasUnethicalWording(text))
        {
            return ConversationGuardResult.Block(UnethicalReply(language), "unethical");
        }

        if (Allows(text, session))
        {
            return ConversationGuardResult.Allow();
        }

        return ConversationGuardResult.Block(OffTopicReply(language), "off-topic");
    }

    public static string CleanReply(string? reply, string? language)
    {
        var text = reply ?? string.Empty;
        if (HasUnethicalWording(text) || IsUnethicalRequest(text))
        {
            return UnethicalReply(language ?? "en");
        }

        return text;
    }

    public static bool HasUnethicalWording(string? text)
    {
        var lower = (text ?? string.Empty).ToLowerInvariant();
        return UnethicalWording.Any(term => lower.Contains(term, StringComparison.Ordinal));
    }

    public static bool IsUnethicalRequest(string? text)
    {
        var lower = (text ?? string.Empty).ToLowerInvariant();
        return UnethicalRequests.Any(term => lower.Contains(term, StringComparison.Ordinal));
    }

    public static string OffTopicReply(string language) => language switch
    {
        "ms" => "Saya boleh membantu tentang marketplace AG ONE, Planview, dan Salesforce. Sila tanya tentang salah satu daripadanya.",
        "ur" => "میں اے جی ون مارکیٹ پلیس، پلان ویو، اور سیلز فورس میں مدد کر سکتی ہوں۔ براہ کرم ان میں سے کسی ایک کے بارے میں پوچھیں۔",
        "hi" => "मैं AG ONE मार्केटप्लेस, Planview और Salesforce में मदद कर सकती हूँ। कृपया इनमें से किसी एक के बारे में पूछें।",
        "ar" => "يمكنني المساعدة في سوق AG ONE وPlanview وSalesforce. يرجى السؤال عن أحدها.",
        "zh" => "我可以协助 AG ONE 商城、Planview 和 Salesforce。请询问其中一项。",
        "ta" => "AG ONE சந்தை, Planview மற்றும் Salesforce பற்றி நான் உதவ முடியும். அவற்றில் ஒன்றைப் பற்றி கேளுங்கள்.",
        "es" => "Puedo ayudar con el marketplace AG ONE, Planview y Salesforce. Pregúnteme sobre uno de ellos.",
        "fr" => "Je peux aider sur la marketplace AG ONE, Planview et Salesforce. Posez-moi une question sur l'un d'eux.",
        _ => "I can help with the AG ONE marketplace, Planview, and Salesforce. Please ask about one of those."
    };

    public static string UnethicalReply(string language) => language switch
    {
        "ms" => "Saya tidak boleh bantu dengan permintaan itu. Sila tanya tentang marketplace AG ONE, Planview, atau Salesforce dengan cara yang hormat.",
        "ur" => "میں اس درخواست میں مدد نہیں کر سکتی۔ براہ کرم اے جی ون مارکیٹ پلیس، پلان ویو، یا سیلز فورس کے بارے میں احترام سے پوچھیں۔",
        "hi" => "मैं उस अनुरोध में मदद नहीं कर सकती। कृपया AG ONE मार्केटप्लेस, Planview या Salesforce के बारे में सम्मान से पूछें।",
        "ar" => "لا أستطيع المساعدة في هذا الطلب. يرجى السؤال باحترام عن سوق AG ONE أو Planview أو Salesforce.",
        "zh" => "我不能协助这类请求。请以尊重的方式询问 AG ONE 商城、Planview 或 Salesforce。",
        "ta" => "அந்த கோரிக்கையில் உதவ முடியாது. AG ONE சந்தை, Planview அல்லது Salesforce பற்றி மரியாதையாக கேளுங்கள்.",
        "es" => "No puedo ayudar con esa solicitud. Pregúnteme con respeto sobre el marketplace AG ONE, Planview o Salesforce.",
        "fr" => "Je ne peux pas aider avec cette demande. Posez-moi une question respectueuse sur la marketplace AG ONE, Planview ou Salesforce.",
        _ => "I can't help with that request. Please ask respectfully about the AG ONE marketplace, Planview, or Salesforce."
    };

    private static bool Allows(string text, ConversationSession session)
    {
        if (session.Metadata.ContainsKey("survey-active") || session.Metadata.ContainsKey("lead-ask"))
        {
            return true;
        }

        if (BuyerRfp.Mentions(text))
        {
            return true;
        }

        if (session.Metadata.ContainsKey("rfp-file") && !BuyerRfp.ClearlyOffTopic(text))
        {
            return true;
        }

        if (text.Contains("diagram", StringComparison.OrdinalIgnoreCase)
            && session.Messages.Any(message => message.Role == "user" && MentionsTopic(message.Content)))
        {
            return true;
        }

        if (session.OfferedSlots.Count > 0 && session.OfferedSlots.Any(slot =>
                text.Equals(slot.Label, StringComparison.OrdinalIgnoreCase)
                || text.Contains(slot.Id, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var topicText = ProductNames.Canonical(text);
        if (AgOneCatalog.Mentions(topicText) || MentionsTopic(topicText) || IsConversationGlue(text) || IsBuyerFact(text) || IsSalesQuestion(text))
        {
            return true;
        }

        var prior = session.Messages.LastOrDefault(message =>
            string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))?.Content;
        var priorTopic = ProductNames.Canonical(prior);
        if (IsFollowUp(text) && prior is not null && (MentionsTopic(priorTopic) || AgOneCatalog.Mentions(priorTopic) || IsBuyerFact(prior)))
        {
            return true;
        }

        return IsFollowUp(text)
               && (session.Prospect.Interest != VendorFocus.Unknown
                   || session.Recommendation is not null
                   || !string.IsNullOrWhiteSpace(session.Prospect.PainPoint));
    }

    private static bool MentionsTopic(string text)
    {
        var lower = text.ToLowerInvariant();
        if (Topics.Any(topic => lower.Contains(topic, StringComparison.Ordinal)))
        {
            return true;
        }

        var words = lower.Split([' ', '\t', '\n', '?', ',', '.', '!', ';', ':', '"', '\'', '/', '-'], StringSplitOptions.RemoveEmptyEntries);
        return words.Any(word => TopicWords.Contains(word));
    }

    private static bool IsConversationGlue(string text)
    {
        var lower = text.Trim().ToLowerInvariant().TrimEnd('.', '!', '?');
        if (lower is "hi" or "hello" or "hey" or "thanks" or "thank you" or "ok" or "okay"
            or "yes" or "no" or "sure" or "please" or "more" or "details"
            or "helo" or "hola" or "bonjour" or "namaste")
        {
            return true;
        }

        return SalesReplyStyle.WantsMoreDetail(text)
               || lower.StartsWith("good morning")
               || lower.StartsWith("good afternoon")
               || lower.Contains("my name is")
               || lower.Contains("i work at")
               || lower.Contains("our company")
               || lower.Contains("we are")
               || lower.Contains("we're")
               || lower.Contains("submitted the form")
               || lower.Contains("i'm a student")
               || lower.Contains("looking for a job")
               || lower.Contains("need salesforce or planview");
    }

    private static bool IsSalesQuestion(string text)
    {
        var lower = text.Trim().ToLowerInvariant();
        return lower.Contains("what should we buy")
               || lower.Contains("what should i buy")
               || lower.Contains("what do you recommend")
               || lower.Contains("recommend a package")
               || lower.Contains("which product")
               || lower.Contains("which one should");
    }

    private static bool IsBuyerFact(string text) =>
        Email.IsMatch(text) || Headcount.IsMatch(text) || TeamsEscalation.FindPhone(text) is not null;

    private static bool IsFollowUp(string text)
    {
        var lower = text.Trim().ToLowerInvariant();
        return lower.StartsWith("and ")
               || lower.StartsWith("what about")
               || lower.StartsWith("how about")
               || lower.StartsWith("how much")
               || lower.StartsWith("how many")
               || lower.Contains("that one")
               || lower is "more details" or "tell me more"
               || IsSalesQuestion(text)
               || SalesReplyStyle.WantsMoreDetail(text);
    }
}

public sealed class ConversationGuardResult
{
    public bool Allowed { get; init; }
    public string Reply { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;

    public static ConversationGuardResult Allow() => new() { Allowed = true, Reason = "in-scope" };

    public static ConversationGuardResult Block(string reply, string reason) => new()
    {
        Allowed = false,
        Reply = reply,
        Reason = reason
    };
}
