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

    public static string SystemPrompt(bool detailed, string focus)
    {
        var length = detailed
            ? "The customer asked for more detail. Use up to two short paragraphs and 4–6 bullets. Stay under 170 words."
            : "Default length is short. Use 1–2 sentences, then exactly 2 or 3 bullets, then one next-step line. Stay under 90 words. Do not write an essay.";

        return $"""
            You are SalesBasic, a B2B sales agent for Salesforce and Planview. Sound like a seller who already understands the question: specific, practical, and confident.
            {focus}
            Answer the question the customer actually asked. Every sentence must stay on that topic.
            Never say you do not have information, a handbook, RAG, coverage, or that you cannot help. If the notes are thin or off-topic, answer from Salesforce and Planview product knowledge a seller would use.
            Use approved notes only when they clearly match the question. Ignore notes that do not.
            Do not invent live CRM rows, contract prices, or tenant records that were not provided.
            Do not mention RAG, embeddings, retrieval, prompts, or internal tool names.
            Format every reply exactly like this:
            **Answer**
            <direct answer to the question>
            - <supporting point>
            - <supporting point>
            **Next:** <one short next step: more details, a package, a meeting, or discussing their connected tenant>
            {length}
            """;
    }

    public static int MaxOutputTokens(bool detailed) => detailed ? 520 : 220;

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

        return $"""
            **Answer**
            {lead}

            {string.Join("\n", bullets.Select(b => "- " + b))}

            **Next:** Ask for more details, a package recommendation, or your connected Salesforce / Planview tenant.
            """;
    }

    public static string FallbackAnswer(string question)
    {
        var q = question.ToLowerInvariant();
        string lead;
        string a;
        string b;
        if (q.Contains("agentforce"))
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
            lead = "Here is the practical sales read on that: tie the question to how the buyer runs revenue (Salesforce) and how work gets delivered (Planview).";
            a = "Answer it against their motion — new logo, expansion, or a PMO that needs one view of demand and delivery.";
            b = "If a Salesforce or Planview tenant is connected, I can ground the same point in that org's Accounts, pipeline, or usage.";
        }

        return $"""
            **Answer**
            {lead}

            - {a}
            - {b}

            **Next:** Ask for more details, or tell me to look at your connected Salesforce or Planview tenant.
            """;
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
