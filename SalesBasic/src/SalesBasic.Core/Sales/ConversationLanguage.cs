namespace SalesBasic.Core.Sales;

/// <summary>
/// Picks the language for a sales turn. Auto follows the customer's words.
/// </summary>
public static class ConversationLanguage
{
    public const string Auto = "auto";

    private static readonly (string Code, string Locale, string Voice, string Name)[] Languages =
    [
        ("en", "en-US", "en-US-AvaNeural", "English"),
        ("ms", "ms-MY", "ms-MY-YasminNeural", "Bahasa Melayu"),
        ("ur", "ur-PK", "ur-PK-UzmaNeural", "Urdu"),
        ("hi", "hi-IN", "hi-IN-SwaraNeural", "Hindi"),
        ("ar", "ar-SA", "ar-SA-ZariyahNeural", "Arabic"),
        ("zh", "zh-CN", "zh-CN-XiaoxiaoNeural", "Chinese"),
        ("ta", "ta-IN", "ta-IN-PallaviNeural", "Tamil"),
        ("es", "es-ES", "es-ES-ElviraNeural", "Spanish"),
        ("fr", "fr-FR", "fr-FR-DeniseNeural", "French")
    ];

    private static readonly string[] MalayWords =
    [
        "apa", "bagaimana", "saya", "anda", "boleh", "untuk", "dengan", "adakah", "kenapa",
        "mengapa", "tolong", "terima", "kasih", "sila", "produk", "mesyuarat", "beli", "harga"
    ];

    public static string Normalize(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested) || requested.Equals(Auto, StringComparison.OrdinalIgnoreCase))
        {
            return Auto;
        }

        var code = requested.Trim().ToLowerInvariant();
        var dash = code.IndexOf('-');
        if (dash > 0)
        {
            code = code[..dash];
        }

        return Languages.Any(item => item.Code == code) ? code : Auto;
    }

    public static string Detect(string? message, string? requested = null)
    {
        var chosen = Normalize(requested);
        if (chosen != Auto)
        {
            return chosen;
        }

        var text = message ?? string.Empty;
        if (text.Any(ch => ch is >= '\u0600' and <= '\u06FF'))
        {
            return text.Any(ch => ch is 'ے' or 'ں' or 'ھ' or 'ٹ' or 'ڈ' or 'ڑ') || text.Contains("کیا") || text.Contains("ہے")
                ? "ur"
                : "ar";
        }

        if (text.Any(ch => ch is >= '\u0900' and <= '\u097F'))
        {
            return "hi";
        }

        if (text.Any(ch => ch is >= '\u0B80' and <= '\u0BFF'))
        {
            return "ta";
        }

        if (text.Any(ch => ch is >= '\u4E00' and <= '\u9FFF'))
        {
            return "zh";
        }

        var words = text.ToLowerInvariant()
            .Split([' ', '\t', '\n', '?', ',', '.', '!', ';', ':', '"', '\''], StringSplitOptions.RemoveEmptyEntries);
        if (words.Count(word => MalayWords.Contains(word)) >= 1 && words.Any(word => word is "apa" or "bagaimana" or "boleh" or "adakah" or "saya" or "anda" or "tolong"))
        {
            return "ms";
        }

        if (words.Any(word => word is "qué" or "cómo" or "gracias" or "hola"))
        {
            return "es";
        }

        if (words.Any(word => word is "bonjour" or "merci" or "comment"))
        {
            return "fr";
        }

        return "en";
    }

    public static string Locale(string code) => Find(code).Locale;

    public static string Voice(string code) => Find(code).Voice;

    public static string Name(string code) => Find(code).Name;

    public static string SearchText(string? question)
    {
        var text = question ?? string.Empty;
        var extra = new List<string>();
        AddAlias(text, extra, "Planview", "پلان ویو", "پلانویو", "planview");
        AddAlias(text, extra, "Salesforce", "سیلز فورس", "سیلز فورس", "salesforce", "sales force");
        AddAlias(text, extra, "Agentforce", "ایجنٹ فورس", "ایجنت فورس", "agentforce");
        AddAlias(text, extra, "AdaptiveWork", "adaptivework", "adaptive work");
        AddAlias(text, extra, "Portfolios", "portfolios");
        return extra.Count == 0 ? text : text + " " + string.Join(" ", extra);
    }

    public static string FromContext(string? buyerContext, string? question)
    {
        if (!string.IsNullOrWhiteSpace(buyerContext))
        {
            foreach (var raw in buyerContext.Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("Language:", StringComparison.OrdinalIgnoreCase))
                {
                    var code = Normalize(line["Language:".Length..].Trim());
                    if (code != Auto)
                    {
                        return code;
                    }
                }
            }
        }

        return Detect(question);
    }

    public static string ReplyInstruction(string code)
    {
        var language = Find(code);
        if (language.Code == "en")
        {
            return "Answer in clear professional English, the way a senior sales person speaks with a customer.";
        }

        return $"The customer is speaking {language.Name}. Answer in {language.Name}, in the same professional sales tone. Keep product names such as AG ONE Safe, AG ONE Hire, AG ONE Work, Salesforce, Planview, and Agentforce unchanged.";
    }

    public static string Welcome(string code, string company)
    {
        return code switch
        {
            "ms" => $"Helo. Saya Sales Basic, ejen jualan marketplace AG ONE untuk {company}. Tanya saya tentang produk AG ONE, ciri-cirinya, apa yang patut dibeli, atau satu mesyuarat dengan pasukan jualan.",
            "ur" => $"السلام علیکم۔ میں سیلز بیسک ہوں، {company} کے لیے اے جی ون مارکیٹ پلیس سیلز ایجنٹ۔ اے جی ون مصنوعات، خصوصیات، خریداری، یا سیلز ٹیم سے میٹنگ کے بارے میں پوچھیں۔",
            "hi" => $"नमस्ते। मैं Sales Basic हूँ, {company} के लिए AG ONE मार्केटप्लेस सेल्स एजेंट। AG ONE उत्पाद, उनकी विशेषताएँ, खरीदारी, या सेल्स टीम से मीटिंग के बारे में पूछें।",
            "ar" => $"مرحباً. أنا Sales Basic، مستشار مبيعات سوق AG ONE لدى {company}. اسألني عن منتجات AG ONE وميزاتها أو ما ينبغي شراؤه أو عن لقاء مع فريق المبيعات.",
            "zh" => $"您好。我是 Sales Basic，{company} 的 AG ONE 商城销售顾问。可以问我 AG ONE 产品、功能、采购建议，或预约销售团队。",
            "ta" => $"வணக்கம். நான் Sales Basic, {company} க்கான AG ONE சந்தை விற்பனை ஆலோசகர். AG ONE தயாரிப்புகள், அம்சங்கள், என்ன வாங்கலாம், அல்லது விற்பனைக் குழு சந்திப்பு பற்றி கேளுங்கள்.",
            "es" => $"Hola. Soy Sales Basic, la asesora de ventas del marketplace AG ONE para {company}. Pregúnteme por los productos AG ONE, sus funciones, qué comprar o una reunión con ventas.",
            "fr" => $"Bonjour. Je suis Sales Basic, la conseillère commerciale de la marketplace AG ONE pour {company}. Posez-moi vos questions sur les produits AG ONE, leurs fonctions, un achat ou un rendez-vous avec l'équipe commerciale.",
            _ => $"Hello. I'm Sales Basic, the AG ONE marketplace sales advisor for {company}. Ask me about an AG ONE product, its features, what to buy, or a meeting with the sales team."
        };
    }

    private static (string Code, string Locale, string Voice, string Name) Find(string code) =>
        Languages.FirstOrDefault(item => item.Code == code, Languages[0]);

    private static void AddAlias(string text, List<string> extra, string english, params string[] aliases)
    {
        if (text.Contains(english, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (aliases.Any(alias => text.Contains(alias, StringComparison.OrdinalIgnoreCase)))
        {
            extra.Add(english);
        }
    }
}
