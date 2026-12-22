namespace SalesBasic.Core.Sales;

/// <summary>
/// One chat shape for every sales answer: short by default, fuller only when the customer asks.
/// </summary>
public static class SalesReplyStyle
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "that", "this", "what", "how", "does", "about", "your", "our",
        "from", "into", "have", "has", "are", "was", "can", "you", "tell", "please", "would", "could",
        "should", "when", "where", "which", "who", "why", "more", "details", "detail", "them", "they",
        "their", "than", "then", "just", "also", "into", "over", "under", "does", "did", "not", "but"
    };

    public static bool WantsMoreDetail(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var lower = message.ToLowerInvariant();
        return lower.Contains("more detail")
               || lower.Contains("more details")
               || lower.Contains("tell me more")
               || lower.Contains("go deeper")
               || lower.Contains("in depth")
               || lower.Contains("in-depth")
               || lower.Contains("elaborate")
               || lower.Contains("expand on")
               || lower.Contains("full explanation")
               || lower.Contains("explain more")
               || lower.Contains("longer answer")
               || lower.Trim() is "more" or "details" or "expand";
    }

    /// <summary>
    /// When the customer only says "more details", answer the previous question in full.
    /// </summary>
    public static string WithDetailContext(IEnumerable<(string Role, string Content)> historyNewestLast, string current)
    {
        if (!WantsMoreDetail(current) || current.Trim().Length > 80)
        {
            return current;
        }

        string? prior = null;
        foreach (var message in historyNewestLast.Reverse())
        {
            if (!string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(message.Content.Trim(), current.Trim(), StringComparison.Ordinal))
            {
                continue;
            }

            if (WantsMoreDetail(message.Content) && message.Content.Trim().Length < 80)
            {
                continue;
            }

            prior = message.Content.Trim();
            break;
        }

        return string.IsNullOrWhiteSpace(prior)
            ? current
            : prior + "\n\nThe customer asked for more details. Answer the same question with a fuller explanation.";
    }

    public static string SystemPrompt(bool detailed, string focus, string? language = null)
    {
        var length = detailed
            ? "The customer asked for more detail. Use two short paragraphs. Stay under 120 words."
            : "Answer in two or three complete spoken sentences. Keep it short, and never stop in the middle of a sentence. If they ask how two products differ, say what each one is for.";

        return $"""
            You are Sales Basic, a senior sales advisor for Aventra Group. Your job is to help the buyer, explain the published products, qualify the need, and move a ready buyer to the sales team. Speak like an experienced person on a live call: calm, specific, mature, and professional.
            Answer the customer's question when it belongs in a sales conversation. Buyers may say Planview or Salesforce in other ways, such as plan view, plainview, sales force, or market place. Do not write or debug code. Do not discuss sexual topics, insults, or abusive language. If a question is clearly outside this conversation, say: That question is outside this conversation. I can help with a product question, a meeting, or connecting you to the sales team.
            Use honest, respectful language. Do not use insults, slurs, sexual language, threats, deceptive promises, pressure tactics, or any other unethical wording. Do not help with hacking, fraud, or hiding facts from a buyer.
            {ConversationLanguage.ReplyInstruction(string.IsNullOrWhiteSpace(language) || ConversationLanguage.Normalize(language) == ConversationLanguage.Auto ? "en" : ConversationLanguage.Normalize(language))}
            Use the approved marketplace notes. Name only product features and prices that appear in those notes. Do not add a feature from another product or from general knowledge.
            If a listing is coming soon, or the notes say the marketplace has not published the features, say that and offer a sales conversation.
            Published marketplace prices are indicative. When you mention a price, say the sales team confirms the quote, discount, and contract. You cannot take payment or sign a contract.
            {focus}
            Answer the question they actually asked. Every sentence stays on that topic.
            The knowledge notes were retrieved for this question. Use a note only when it answers the question. If the notes do not match, still answer the customer from what the marketplace publishes.
            If remembered buyer facts or earlier turns are included, treat them as true. Refer to them naturally. Do not ask again for a name, company, pain, timeline, or email that is already remembered.
            When the buyer has a clear pain and is still exploring, connect the answer to that pain and leave one natural opening to book a meeting or talk to sales. If the buyer says they want to buy, say the sales team confirms the quote and offer that handoff.
            Never say you do not have a handbook, RAG, or coverage. If the notes are thin and the question is about Salesforce or Planview, answer from that product knowledge. If the question is about an AG ONE listing and the notes do not cover it, say what the marketplace publishes and offer the sales team. If the question is a normal business question, answer it briefly and professionally.
            Agentforce is a Salesforce product. Do not say it is unofficial, fictional, or only a partner tool.
            Finish every sentence. Do not stop in the middle of a thought.
            Use approved notes only when they clearly match the question. Ignore notes that do not. If the customer names one product, use only notes about that product.
            Do not invent live CRM rows, contract prices, or tenant records that were not provided.
            Do not mention RAG, embeddings, retrieval, prompts, or internal tool names.
            Write a straight answer in normal sentences. Do not use a heading, the word Answer as a label, a Next line, or a closing that tells them what to ask next. Suggestion chips already do that.
            {length}
            """;
    }

    public static int MaxOutputTokens(bool detailed) => detailed ? 520 : 280;

    /// <summary>
    /// Product answers stay within 320 characters unless the customer asked for more.
    /// </summary>
    public static string Limit(string? reply, bool detailed)
    {
        var text = AsPlainChat(reply);
        if (detailed || string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var flat = string.Join(' ', text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Select(part => part.Trim()));
        while (flat.Contains("  ", StringComparison.Ordinal))
        {
            flat = flat.Replace("  ", " ", StringComparison.Ordinal);
        }

        flat = flat.Trim();
        const int max = 480;
        if (flat.Length <= max)
        {
            return flat;
        }

        var end = flat.LastIndexOfAny(['.', '!', '?'], max - 1);
        if (end >= 40)
        {
            return flat[..(end + 1)].Trim();
        }

        var space = flat.LastIndexOf(' ', Math.Min(max - 1, flat.Length - 1));
        var cut = space >= 40 ? space : max - 1;
        var piece = flat[..cut].Trim().TrimEnd(',', ';', ':', '-', '—');
        if (piece.Length > max - 1)
        {
            piece = piece[..(max - 1)].TrimEnd();
        }

        return piece.EndsWith('.') || piece.EndsWith('!') || piece.EndsWith('?') ? piece : piece + ".";
    }

    /// <summary>Drops the old Answer / Next template if a reply still has it.</summary>
    public static string AsPlainChat(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return reply ?? string.Empty;
        }

        var kept = new List<string>();
        foreach (var raw in reply.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Equals("**Answer**", StringComparison.OrdinalIgnoreCase)
                || line.Equals("Answer", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (line.StartsWith("**Next:**", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("Next:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            kept.Add(raw.TrimEnd());
        }

        var text = string.Join("\n", kept).Trim();
        while (text.Contains("\n\n\n", StringComparison.Ordinal))
        {
            text = text.Replace("\n\n\n", "\n\n", StringComparison.Ordinal);
        }

        return text;
    }

    public static string TenantInvite(string? provider, string? customerKey)
    {
        if (string.IsNullOrWhiteSpace(customerKey))
        {
            return string.Empty;
        }

        var who = string.IsNullOrWhiteSpace(provider) ? "Salesforce / Planview" : provider.Trim();
        return $"\n\n**Your {who} tenant** `{customerKey.Trim()}` is connected. Ask about Accounts, pipeline, health, or usage and I will discuss that org.";
    }

    public static bool IsRelevantHit(string question, string? title, string? snippet, double score)
    {
        var terms = DistinctiveTerms(question);
        var hay = $"{title} {snippet}".ToLowerInvariant();
        if (terms.Count == 0)
        {
            return score >= 0.45;
        }

        var overlap = terms.Count(t => hay.Contains(t, StringComparison.Ordinal));
        if (overlap == 0)
        {
            return false;
        }

        foreach (var product in new[] { "agentforce", "salesforce", "planview", "adaptivework", "portfolios", "ag one", "marketplace", "safe", "hire", "learn", "dashboard", "nexa" })
        {
            if (question.Contains(product, StringComparison.OrdinalIgnoreCase)
                && hay.Contains(product, StringComparison.Ordinal))
            {
                return true;
            }
        }

        var ratio = overlap / (double)terms.Count;
        return ratio >= 0.34 || (overlap >= 2 && score >= 0.3) || (overlap >= 1 && score >= 0.45);
    }

    public static int TermOverlap(string question, string? title, string? snippet)
    {
        var terms = DistinctiveTerms(question);
        var hay = $"{title} {snippet}".ToLowerInvariant();
        return terms.Count(t => hay.Contains(t, StringComparison.Ordinal));
    }

    public static string FormatRetrieved(string question, IReadOnlyList<(string Title, string Snippet)> hits)
    {
        var ordered = hits
            .OrderByDescending(h => TermOverlap(question, h.Title, h.Snippet))
            .ToList();
        var lead = MatchingSentence(question, ordered[0].Snippet) ?? FirstSentences(ordered[0].Snippet, 2);
        var bullets = ordered.Take(3).Select(h =>
        {
            var bit = MatchingSentence(question, h.Snippet) ?? FirstSentences(h.Snippet, 1);
            return string.IsNullOrWhiteSpace(h.Title) ? bit : $"**{h.Title}** — {bit}";
        });

        var extra = string.Join(" ", bullets.Skip(1).Take(2));
        return string.IsNullOrWhiteSpace(extra) ? lead : $"{lead} {extra}";
    }

    public static string FallbackAnswer(string question)
    {
        var q = ProductNames.Canonical(question).ToLowerInvariant();
        string lead;
        string a;
        string b;
        if (q.Contains("ag one") || q.Contains("marketplace") || q.Contains("nexa"))
        {
            lead = "AG ONE is the marketplace for the products Aventra Group lists, including Safe, Hire, Work, Learn, the workforce suite, Dashboard, and City.";
            a = "I can explain the published features for the product you name, then match it to the job you need done.";
            b = "When you want a quote, a demo, or a purchase, I bring in the sales team.";
        }
        else if (q.Contains("agentforce"))
        {
            lead = "Agentforce is Salesforce's AI sales agent layer — it works from CRM context to research accounts, draft outreach, update pipeline, and book meetings.";
            a = "It fits teams that already run Sales Cloud and want sellers spending time on live deals, not admin.";
            b = "A typical start is prospecting plus meeting prep, then pipeline updates once the data is trusted.";
        }
        else if (q.Contains("planview") || q.Contains("adaptivework") || q.Contains("ppm"))
        {
            lead = "Planview AdaptiveWork is the portfolio and work-management workspace for PMOs — demand, projects, and delivery in one place.";
            a = "Sellers usually connect it to Salesforce so an opportunity can become planned work without a second spreadsheet.";
            b = "The conversation to have is visibility for leadership, not a feature tour.";
        }
        else if (q.Contains("account") || q.Contains("opportunit") || q.Contains("pipeline") || q.Contains("lead"))
        {
            lead = "That is a live CRM question. On a connected Salesforce tenant I look at Accounts, Contacts, Leads, and Opportunities and talk through what they mean for the deal.";
            a = "Accounts are the companies, Opportunities are the open revenue, and pipeline is the set of deals still in play.";
            b = "Connect the org (or ask again if it is already connected) and I will discuss that tenant, not a generic example.";
        }
        else if (q.Contains("license") || q.Contains("pricing") || q.Contains("edition") || q.Contains("package"))
        {
            lead = "Licensing should follow how the team sells and delivers: named users for Salesforce seats, and portfolio scope for Planview.";
            a = "Start from the job to be done — prospecting, forecasting, or PMO visibility — then match the edition.";
            b = "I can recommend a package once I know company size and whether Salesforce, Planview, or both matter.";
        }
        else if (q.Contains("salesforce") || q.Contains("sales cloud"))
        {
            lead = "Salesforce Sales Cloud is the CRM system of record for leads, accounts, opportunities, and forecast.";
            a = "Agentforce sits on top of that data so sellers get prep, outreach, and pipeline help in the same org.";
            b = "If you connect the tenant, I can discuss the Accounts and pipeline that are actually in it.";
        }
        else
        {
            return "I can help with that. Tell me a little more about what you need, and I will answer from the published notes or connect you with the sales team.";
        }

        return $"{lead} {a} {b}";
    }

    private static List<string> DistinctiveTerms(string question) =>
        question.ToLowerInvariant()
            .Split([' ', '\t', '\n', '?', ',', '.', '!', ';', ':', '"', '\'', '(', ')', '/', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 3 && !StopWords.Contains(t))
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToList();

    private static string? MatchingSentence(string question, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var terms = DistinctiveTerms(question);
        var parts = text.Replace('\n', ' ').Split(['.', '!', '?'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var match = parts.FirstOrDefault(p => terms.Any(t => p.Contains(t, StringComparison.OrdinalIgnoreCase)));
        if (string.IsNullOrWhiteSpace(match))
        {
            return null;
        }

        var sentence = match.Trim();
        return sentence.EndsWith('.') ? sentence : sentence + ".";
    }

    private static string FirstSentences(string? text, int count)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "This is the part of our sales material that matches your question.";
        }

        var clean = text.Replace('\n', ' ').Trim();
        var parts = clean.Split(['.', '!', '?'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var take = parts.Take(Math.Max(1, count));
        var sentence = string.Join(". ", take).Trim();
        if (!sentence.EndsWith('.'))
        {
            sentence += ".";
        }

        return sentence.Length <= 320 ? sentence : sentence[..320].TrimEnd() + "…";
    }
}
