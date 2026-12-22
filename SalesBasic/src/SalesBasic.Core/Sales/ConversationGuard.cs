using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Lets a normal sales conversation continue. Blocks only requests that are
/// outside the conversation, ask for code, or use sexual or negative language.
/// </summary>
public static class ConversationGuard
{
    private static readonly Regex Word = new(
        @"[a-z0-9']+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] HarmfulRequests =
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

    private static readonly string[] SexualTerms =
    [
        "sexual", "sexually", "porn", "pornography", "nude", "nudes", "naked",
        "erotic", "erotica", "onlyfans", "xxx", "rape", "molest", "incest",
        "child sexual", "blowjob", "handjob", "orgasm", "fetish", "hentai"
    ];

    private static readonly string[] SexualWords =
    [
        "sex"
    ];

    private static readonly string[] NegativeTerms =
    [
        "kill yourself", "stupid customer", "idiot buyer", "hate you",
        "guaranteed discount", "secret bribe", "fake the quote",
        "fuck", "fucking", "shit", "bitch", "asshole", "bastard",
        "slut", "whore", "retard", "nazi", "idiot", "stupid", "dumbass",
        "shut up", "go to hell", "piece of shit"
    ];

    private static readonly string[] CodingPhrases =
    [
        "write code", "write a program", "write a function", "write a script",
        "debug this", "debug my", "fix this bug", "source code", "stack overflow",
        "pull request", "unit test", "leetcode", "compile this", "refactor this",
        "python script", "javascript function", "typescript", "c# code", "java code",
        "sql query for", "regular expression", "npm install", "github repo",
        "implement a class", "code review", "programming question", "coding question"
    ];

    private static readonly string[] CodingWords =
    [
        "python", "javascript", "golang", "kotlin", "ruby", "php", "matlab",
        "leetcode", "compiler", "debugging", "refactor"
    ];

    private static readonly string[] OutOfContext =
    [
        "weather", "poem", "poetry", "football", "soccer", "cricket score",
        "recipe", "movie", "netflix", "horoscope", "lottery", "celebrity",
        "tell me a joke", "joke", "song lyrics", "write a story", "homework",
        "video game", "minecraft", "fortnite"
    ];

    public static ConversationGuardResult Check(string? message, ConversationSession session)
    {
        var language = session.Metadata.GetValueOrDefault("language") ?? "en";
        var text = (message ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return ConversationGuardResult.Block(OffTopicReply(language), "empty");
        }

        if (IsRestricted(text))
        {
            return ConversationGuardResult.Block(UnethicalReply(language), "unethical");
        }

        if (IsCodingRequest(text))
        {
            return ConversationGuardResult.Block(CodingReply(language), "coding");
        }

        if (session.Metadata.ContainsKey("survey-active") || session.Metadata.ContainsKey("lead-ask")
            || session.Metadata.ContainsKey("handoff-calendar")
            || session.Metadata.ContainsKey("buyer-case-ask")
            || session.Metadata.ContainsKey("buyer-case-calendar"))
        {
            return ConversationGuardResult.Allow();
        }

        if (IsOutOfContext(text))
        {
            return ConversationGuardResult.Block(OffTopicReply(language), "off-topic");
        }

        return ConversationGuardResult.Allow();
    }

    public static string CleanReply(string? reply, string? language)
    {
        var text = reply ?? string.Empty;
        if (HasUnethicalWording(text) || IsUnethicalRequest(text) || HasSexualContent(text))
        {
            return UnethicalReply(language ?? "en");
        }

        if (IsCodingRequest(text) && text.Contains("```", StringComparison.Ordinal))
        {
            return CodingReply(language ?? "en");
        }

        return text;
    }

    public static bool IsRestricted(string? text) =>
        IsUnethicalRequest(text) || HasUnethicalWording(text) || HasSexualContent(text);

    public static bool HasUnethicalWording(string? text) => ContainsAny(text, NegativeTerms);

    public static bool IsUnethicalRequest(string? text) => ContainsAny(text, HarmfulRequests);

    public static bool HasSexualContent(string? text) =>
        ContainsAny(text, SexualTerms) || ContainsWord(text, SexualWords);

    public static bool IsCodingRequest(string? text) =>
        ContainsAny(text, CodingPhrases) || ContainsWord(text, CodingWords)
        || ContainsAny(text, ["write me code", "show me the code", "help me code", "fix my code"]);

    public static bool IsOutOfContext(string? text) => ContainsAny(text, OutOfContext);

    public static string OffTopicReply(string language) => language switch
    {
        "ms" => "Soalan itu di luar perbualan ini. Saya boleh bantu dengan soalan produk, mesyuarat, atau menghubungkan anda kepada pasukan jualan.",
        "ur" => "یہ سوال اس گفتگو سے باہر ہے۔ میں مصنوعات، میٹنگ، یا سیلز ٹیم سے رابطے میں مدد کر سکتی ہوں۔",
        "hi" => "यह प्रश्न इस बातचीत से बाहर है। मैं उत्पाद, मीटिंग, या सेल्स टीम से जोड़ने में मदद कर सकती हूँ।",
        "ar" => "هذا السؤال خارج هذه المحادثة. يمكنني المساعدة في سؤال عن المنتج أو اجتماع أو التواصل مع فريق المبيعات.",
        "zh" => "这个问题不在本次对话范围内。我可以协助产品问题、会议，或帮您联系销售团队。",
        "ta" => "இந்தக் கேள்வி இந்த உரையாடலுக்கு வெளியே உள்ளது. தயாரிப்பு, சந்திப்பு, அல்லது விற்பனைக் குழுவை இணைக்க நான் உதவ முடியும்.",
        "es" => "Esa pregunta queda fuera de esta conversación. Puedo ayudar con un producto, una reunión o el contacto con el equipo comercial.",
        "fr" => "Cette question sort de cette conversation. Je peux aider sur un produit, un rendez-vous, ou la mise en relation avec l'équipe commerciale.",
        _ => "That question is outside this conversation. I can help with a product question, a meeting, or connecting you to the sales team."
    };

    public static string CodingReply(string language) => language switch
    {
        "ms" => "Saya boleh bantu dengan soalan produk dan jualan. Saya tidak boleh menulis atau menyahpepijat kod dalam perbualan ini.",
        _ => "I can help with product and sales questions. I cannot write or debug code in this conversation."
    };

    public static string UnethicalReply(string language) => language switch
    {
        "ms" => "Saya tidak boleh bantu dengan permintaan itu. Sila kekalkan perbualan secara profesional, dan saya akan bantu dengan soalan jualan anda.",
        "ur" => "میں اس درخواست میں مدد نہیں کر سکتی۔ براہ کرم گفتگو پیشہ ورانہ رکھیں، اور میں آپ کے سیلز سوالات میں مدد کروں گی۔",
        "hi" => "मैं उस अनुरोध में मदद नहीं कर सकती। कृपया बातचीत पेशेवर रखें, और मैं आपके सेल्स प्रश्नों में मदद करूँगी।",
        "ar" => "لا أستطيع المساعدة في هذا الطلب. يرجى إبقاء المحادثة مهنية، وسأساعد في أسئلة المبيعات.",
        "zh" => "我不能协助这类请求。请保持专业沟通，我会协助您的销售问题。",
        "ta" => "அந்த கோரிக்கையில் உதவ முடியாது. உரையாடலை தொழில்முறையாக வைத்திருங்கள், விற்பனை கேள்விகளில் உதவுகிறேன்.",
        "es" => "No puedo ayudar con esa solicitud. Mantenga la conversación profesional y le ayudaré con sus preguntas comerciales.",
        "fr" => "Je ne peux pas aider avec cette demande. Gardez un échange professionnel, et je vous aiderai sur vos questions commerciales.",
        _ => "I cannot help with that request. Please keep the conversation professional, and I will help with your sales questions."
    };

    private static bool ContainsAny(string? text, IEnumerable<string> terms)
    {
        var lower = (text ?? string.Empty).ToLowerInvariant();
        return terms.Any(term => lower.Contains(term, StringComparison.Ordinal));
    }

    private static bool ContainsWord(string? text, IEnumerable<string> words)
    {
        var found = Word.Matches(text ?? string.Empty).Select(match => match.Value.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        return words.Any(found.Contains);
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
