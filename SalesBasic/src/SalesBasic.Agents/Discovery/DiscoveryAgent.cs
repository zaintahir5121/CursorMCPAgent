using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Agents.Discovery;

public sealed class DiscoveryAgent(ILogger<DiscoveryAgent> logger) : IAgent
{
    private static readonly Regex EmailRegex = new(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CompanyPhrase = new(
        @"\b(?:we(?:'re| are)|company(?: name)? is|i work at|i'm from|this is)\s+([A-Za-z0-9&.'-]+(?:\s+[A-Za-z0-9&.'-]+){0,3})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LeadingCompany = new(
        @"^([A-Z][A-Za-z0-9&.'-]+(?:\s+[A-Z][A-Za-z0-9&.'-]+){0,2})\s+(?:wants|want|needs|need|bought|uses|using|has|have)\b",
        RegexOptions.Compiled);
    private static readonly HashSet<string> NotACompanyWord = new(StringComparer.OrdinalIgnoreCase)
    {
        "wants", "want", "needs", "need", "is", "are", "has", "have", "looking", "using", "uses",
        "about", "for", "with", "and", "the", "our", "my", "agentforce", "salesforce", "planview"
    };
    private static readonly HashSet<string> CompanyStop = new(StringComparer.OrdinalIgnoreCase)
    {
        "interested", "looking", "evaluating", "using", "currently", "hoping", "trying", "not", "a", "the", "an", "new", "ready",
        "we", "i", "you", "they", "our", "my"
    };
    private static readonly HashSet<string> FreeMailHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail", "outlook", "hotmail", "yahoo", "icloud", "live", "proton", "aol", "msn"
    };

    public string Name => "discovery";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        if (session.Stage is ConversationStage.Greeting or ConversationStage.Discovery)
        {
            return true;
        }

        // Re-enter discovery if critical fields are missing and user shares contact info.
        return string.IsNullOrWhiteSpace(session.Prospect.Email) && EmailRegex.IsMatch(userMessage);
    }

    public Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var text = userMessage.Trim();
        ExtractSignals(session.Prospect, text);
        session.Prospect.FitScore = Score(session.Prospect);

        logger.LogInformation("Discovery updated session {SessionId} fit={Fit}", session.SessionId, session.Prospect.FitScore);

        if (session.Prospect.Interest == VendorFocus.Unknown && string.IsNullOrWhiteSpace(session.Prospect.PainPoint))
        {
            return Task.FromResult(new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Discovery,
                Reply = "Happy to help. Which AG ONE product, Planview, or Salesforce topic should we start with?",
                QuickReplies = ["AG ONE Safe", "AG ONE Hire", "AG ONE Work", "Not sure yet"]
            });
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return Task.FromResult(new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Discovery,
                Reply = $"Great — focusing on **{VendorLabel(session.Prospect.Interest)}**. What's your company name?",
                QuickReplies = []
            });
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.PainPoint))
        {
            return Task.FromResult(new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Discovery,
                Reply = $"Got it — {session.Prospect.Company}. What challenge are you trying to solve?",
                QuickReplies =
                [
                    "Need security and compliance",
                    "Need hiring or core HR",
                    "Need workforce learning",
                    "Need Salesforce or Planview"
                ]
            });
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Email))
        {
            return Task.FromResult(new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Discovery,
                Reply = "Happy to tailor a recommendation. What's the best work email so our sales team can follow up if useful? (You can also keep chatting anonymously.)",
                QuickReplies = ["Ask a product question first", "Recommend a package"]
            });
        }

        session.Prospect.ConsentToContact = true;
        return Task.FromResult(new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Recommendation,
            Reply = $"Thanks{NameSuffix(session.Prospect)}. I have enough context to recommend a package for {session.Prospect.Company}. " +
                    "Want a tailored recommendation, or do you have a product question first?",
            QuickReplies = ["Recommend a package", "Ask about AG ONE Safe", "Ask about AG ONE Hire", "Talk to sales"]
        });
    }

    internal static void ExtractSignals(ProspectProfile prospect, string text)
    {
        var lower = SalesBasic.Core.Sales.ProductNames.Canonical(text).ToLowerInvariant();

        if (lower.Contains("both") || (lower.Contains("salesforce") && lower.Contains("planview")))
        {
            prospect.Interest = VendorFocus.Both;
        }
        else if (lower.Contains("salesforce") || lower.Contains("sfdc") || lower.Contains("sales cloud") || lower.Contains("agentforce"))
        {
            prospect.Interest = VendorFocus.Salesforce;
        }
        else if (lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("ppm"))
        {
            prospect.Interest = VendorFocus.Planview;
        }

        var phone = SalesBasic.Core.Sales.TeamsEscalation.FindPhone(text);
        if (!string.IsNullOrWhiteSpace(phone))
        {
            prospect.Phone = phone;
        }

        var email = EmailRegex.Match(text);
        if (email.Success)
        {
            prospect.Email = email.Value;
            if (string.IsNullOrWhiteSpace(prospect.FullName))
            {
                var local = email.Value.Split('@')[0].Replace('.', ' ').Replace('_', ' ');
                prospect.FullName = string.Join(' ', local.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
            }

        }

        if (string.IsNullOrWhiteSpace(prospect.Company))
        {
            var named = CompanyPhrase.Match(text);
            var leading = named.Success ? null : LeadingCompany.Match(text);
            var company = named.Success
                ? named.Groups[1].Value.Trim().TrimEnd('.', ',')
                : leading is { Success: true } ? leading.Groups[1].Value.Trim() : "";
            var stop = company.IndexOfAny(['.', ',', ';']);
            if (stop > 1)
            {
                company = company[..stop].Trim();
            }
            var first = company.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (company.Length >= 2 && !CompanyStop.Contains(first) && !NotACompanyWord.Contains(first))
            {
                prospect.Company = company;
            }
        }

        if (string.IsNullOrWhiteSpace(prospect.Company) && !string.IsNullOrWhiteSpace(prospect.Email) && prospect.Email.Contains('@'))
        {
            var host = prospect.Email.Split('@')[^1].Split('.')[0];
            if (!FreeMailHosts.Contains(host) && host.Length >= 2)
            {
                prospect.Company = char.ToUpperInvariant(host[0]) + host[1..];
            }
        }

        if (lower.Contains("implementation") || lower.Contains("license") || lower.Contains("integrat") ||
            lower.Contains("advisory") || lower.Contains("ppm") || lower.Contains("crm") ||
            AgOneCatalog.Mentions(text) || lower.Contains("not sure") || IsNeedChoice(lower))
        {
            prospect.PainPoint ??= text.Trim();
        }

        var nameWords = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if ((nameWords.Length is >= 1 and <= 3) &&
            !lower.Contains('@') &&
            !lower.Contains('?') &&
            prospect.Interest != VendorFocus.Unknown &&
            string.IsNullOrWhiteSpace(prospect.Company) &&
            !IsQuickReply(lower) &&
            nameWords.All(w => !NotACompanyWord.Contains(w.TrimEnd('.', ','))))
        {
            prospect.Company = text.Trim();
        }

        if (lower.Contains("this quarter") || lower.Contains("asap") || lower.Contains("urgent"))
        {
            prospect.Timeline = "This quarter";
        }
        else if (lower.Contains("next quarter") || lower.Contains("evaluating"))
        {
            prospect.Timeline = "Next quarter";
        }

        QualifyLead.Read(prospect, text);
        if (prospect.EmployeeCount is null)
        {
            if (lower.Contains("enterprise") || lower.Contains("1000+") || lower.Contains("global"))
            {
                prospect.CompanySize = "Enterprise";
            }
            else if (lower.Contains("mid-market") || lower.Contains("midmarket"))
            {
                prospect.CompanySize = "Mid-market";
            }
        }

        foreach (var role in new[] { "cio", "ceo", "vp sales", "vp", "director", "pmo", "sales ops", "revops", "founder", "procurement" })
        {
            if (lower.Contains(role))
            {
                prospect.Role = role.ToUpperInvariant() switch
                {
                    "CIO" => "CIO",
                    "CEO" => "CEO",
                    "PMO" => "PMO Director",
                    _ => char.ToUpperInvariant(role[0]) + role[1..]
                };
                break;
            }
        }

        if (lower.Contains("trial") || lower.Contains("free trial"))
        {
            prospect.IsTrialUser = true;
        }

        if (lower.Contains("existing customer") || lower.Contains("we already use") || lower.Contains("current customer"))
        {
            prospect.IsExistingCustomer = true;
        }
    }

    internal static int Score(ProspectProfile p)
    {
        var score = 10;
        if (p.Interest != VendorFocus.Unknown) score += 20;
        if (!string.IsNullOrWhiteSpace(p.Company)) score += 15;
        if (!string.IsNullOrWhiteSpace(p.PainPoint)) score += 20;
        if (!string.IsNullOrWhiteSpace(p.Email)) score += 20;
        if (!string.IsNullOrWhiteSpace(p.Timeline)) score += 10;
        if (!string.IsNullOrWhiteSpace(p.CompanySize)) score += 5;
        return Math.Min(score, 100);
    }

    internal static bool IsNeedChoice(string lower) =>
        lower.Contains("security") || lower.Contains("compliance") ||
        lower.Contains("hiring") || lower.Contains("recruitment") || lower.Contains("core hr") ||
        lower.Contains("learning") || lower.Contains("workforce") ||
        lower.Contains("salesforce or planview");

    private static bool IsQuickReply(string lower) =>
        lower is "salesforce" or "planview" or "both salesforce & planview" or "not sure yet" or
            "recommend a package" or "ask a product question first" or "talk to sales" or
            "need security and compliance" or "need hiring or core hr" or
            "need workforce learning" or "need salesforce or planview" or
            "ag one safe" or "ag one hire" or "ag one work";

    private static string VendorLabel(VendorFocus focus) => focus switch
    {
        VendorFocus.Salesforce => "Salesforce",
        VendorFocus.Planview => "Planview",
        VendorFocus.Both => "Salesforce + Planview",
        _ => "your platforms"
    };

    private static string NameSuffix(ProspectProfile p) =>
        string.IsNullOrWhiteSpace(p.FullName) ? string.Empty : $", {p.FullName.Split(' ')[0]}";
}
