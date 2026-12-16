using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>Seller read of one deal from the conversation and any Salesforce signals already on the session.</summary>
public sealed class DealRead
{
    public string Deal { get; set; } = "This conversation";
    public string NextAction { get; set; } = string.Empty;
    public string NextWhy { get; set; } = string.Empty;
    public IReadOnlyList<string> Signals { get; set; } = [];
    public string Coaching { get; set; } = string.Empty;
    public string CoachPattern { get; set; } = string.Empty;
    public string FollowUpSubject { get; set; } = string.Empty;
    public string FollowUpDraft { get; set; } = string.Empty;
    public string CrmUpdate { get; set; } = string.Empty;
    public string Risk { get; set; } = "low";
    public string Momentum { get; set; } = "steady";
    public string RiskNote { get; set; } = string.Empty;
    public string MomentumNote { get; set; } = string.Empty;
}

public static class DealSignalAdvisor
{
    public static DealRead Read(ConversationSession session)
    {
        var p = session.Prospect;
        var dealName = FirstDeal(session) ?? p.Company ?? "This conversation";
        var signals = CollectSignals(session, dealName);
        var unnamed = string.IsNullOrWhiteSpace(p.Company) && string.IsNullOrWhiteSpace(p.Email);
        var riskScore = unnamed ? 0 : ScoreRisk(session);
        var risk = riskScore >= 45 ? "high" : riskScore >= 25 ? "watch" : "low";
        var momentum = unnamed ? "steady" : ScoreMomentum(session, risk);
        var (action, why) = NextAction(session, dealName, risk);
        var (coaching, pattern) = Coach(session, risk);
        var subject = $"Following up — {p.Company ?? dealName}";
        var draft = Draft(session, dealName, action);
        var crm = string.IsNullOrWhiteSpace(p.Email) || string.IsNullOrWhiteSpace(p.Company)
            ? "CRM update waits on a work email and company. The draft is ready either way."
            : $"CRM update writes company, interest, next action ({action}), risk {risk}, and momentum {momentum}.";

        return new DealRead
        {
            Deal = dealName,
            NextAction = action,
            NextWhy = why,
            Signals = signals,
            Coaching = coaching,
            CoachPattern = pattern,
            FollowUpSubject = subject,
            FollowUpDraft = draft,
            CrmUpdate = crm,
            Risk = risk,
            Momentum = momentum,
            RiskNote = RiskNote(session, risk, dealName),
            MomentumNote = MomentumNote(session, momentum)
        };
    }

    public static string Format(DealRead read, string kind, string? crmLine = null)
    {
        var bullets = read.Signals.Take(3).Select(s => $"- {s}");
        var list = string.Join("\n", bullets);
        return kind switch
        {
            "coach" => $"""
                        **Answer**
                        {read.Coaching}

                        - Pattern: {read.CoachPattern}
                        - On **{read.Deal}**: {read.NextAction}
                        - {read.NextWhy}

                        **Next:** Use that on the next touch, then update CRM the same day.
                        """,
            "followup" => $"""
                           **Answer**
                           Follow-up draft for **{read.Deal}**. {read.CrmUpdate}{(string.IsNullOrWhiteSpace(crmLine) ? "" : " " + crmLine)}

                           - Subject: {read.FollowUpSubject}
                           - {read.FollowUpDraft}

                           **Next:** Send the note, or say talk to sales if a person should own the call.
                           """,
            "risk" => $"""
                       **Answer**
                       **{read.Deal}** — Risk **{read.Risk}**, momentum **{read.Momentum}**.

                       - {read.RiskNote}
                       - {read.MomentumNote}
                       - Next best action: {read.NextAction}

                       **Next:** Act on that one move before you open another deal.
                       """,
            _ => $"""
                  **Answer**
                  On **{read.Deal}**, the next best action is: {read.NextAction}

                  {list}
                  - {read.NextWhy}

                  **Next:** Do that before you add another topic.
                  """
        };
    }

    public static string? Kind(string message)
    {
        var lower = message.ToLowerInvariant();
        if (lower.Contains("coach") || lower.Contains("top performer") || lower.Contains("top seller"))
        {
            return "coach";
        }

        if (lower.Contains("follow-up") || lower.Contains("follow up") || lower.Contains("update crm")
            || lower.Contains("update the crm") || lower.Contains("crm update"))
        {
            return "followup";
        }

        if (lower.Contains("pipeline risk") || lower.Contains("momentum") || lower.Contains("deal at risk")
            || lower.Contains("is this deal"))
        {
            return "risk";
        }

        if (lower.Contains("next best") || lower.Contains("best action") || lower.Contains("what should i do")
            || lower.Contains("what should we do") || lower.Contains("next step on this deal"))
        {
            return "next";
        }

        return null;
    }

    private static List<string> CollectSignals(ConversationSession session, string dealName)
    {
        var p = session.Prospect;
        var signals = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.Company))
        {
            signals.Add($"Company {p.Company}" + (p.IsExistingCustomer ? " is an existing customer" : " is a new logo"));
        }

        if (p.Interest != VendorFocus.Unknown)
        {
            signals.Add($"Interest is {p.Interest}");
        }

        signals.Add($"Fit {p.FitScore} · {p.Qualification}");
        if (!string.IsNullOrWhiteSpace(p.Timeline))
        {
            signals.Add($"Timeline {p.Timeline}");
        }
        else
        {
            signals.Add("No timeline yet");
        }

        if (session.Meeting is not null)
        {
            signals.Add("A meeting is already booked");
        }

        var deals = MetaList(session, "sf-deals");
        if (deals.Count > 0)
        {
            signals.Add($"Open deal: {deals[0]}");
        }

        var lost = MetaList(session, "sf-lost-names");
        if (lost.Count > 0)
        {
            signals.Add($"Closed-lost still on the account: {lost[0]}");
        }

        if (decimal.TryParse(session.Metadata.GetValueOrDefault("sf-pipeline"), out var amount) && amount > 0)
        {
            signals.Add($"Open pipeline {amount:0}");
        }

        if (signals.Count == 0)
        {
            signals.Add($"{dealName} has no company signals yet");
        }

        return signals;
    }

    private static int ScoreRisk(ConversationSession session)
    {
        var p = session.Prospect;
        var score = 0;
        if (string.IsNullOrWhiteSpace(p.Timeline)) score += 20;
        if (session.Meeting is null && p.FitScore < 50) score += 15;
        if (MetaList(session, "sf-lost-names").Count > 0) score += 25;
        if (p.Qualification == QualificationStatus.Nurture) score += 20;
        if (string.IsNullOrWhiteSpace(p.Email)) score += 10;
        if (session.Metadata.ContainsKey("pv-enriched") && !p.PlanviewTenantHealthy) score += 15;
        if (session.Meeting is not null) score -= 20;
        if (p.Qualification == QualificationStatus.Qualified) score -= 15;
        if (p.Interest == VendorFocus.Both) score -= 5;
        return Math.Clamp(score, 0, 100);
    }

    private static string ScoreMomentum(ConversationSession session, string risk)
    {
        var p = session.Prospect;
        if (session.Meeting is not null || (p.Qualification == QualificationStatus.Qualified && p.FitScore >= 60))
        {
            return "rising";
        }

        if (p.Qualification == QualificationStatus.Nurture
            || string.Equals(p.Timeline, "Next year", StringComparison.OrdinalIgnoreCase)
            || (risk == "high" && session.Meeting is null))
        {
            return "cooling";
        }

        return "steady";
    }

    private static (string Action, string Why) NextAction(ConversationSession session, string dealName, string risk)
    {
        var p = session.Prospect;
        if (string.IsNullOrWhiteSpace(p.Company) || string.IsNullOrWhiteSpace(p.Email))
        {
            return ("Capture the company and work email so this deal can be owned.",
                "A next action without a name and inbox does not reach anyone.");
        }

        var lost = MetaList(session, "sf-lost-names");
        if (lost.Count > 0 && risk == "high")
        {
            return ($"Reopen {lost[0]} with one question: what changed since it was lost?",
                "Top sellers do not pitch over a closed-lost deal. They ask what is different now.");
        }

        if (string.IsNullOrWhiteSpace(p.Timeline))
        {
            return ("Ask for a date this quarter before you send more product detail.",
                "No timeline is the strongest stall signal on this deal.");
        }

        if (p.Qualification == QualificationStatus.Qualified && session.Meeting is null)
        {
            return ("Book the meeting today. Do not send another deck first.",
                $"{p.Company} already clears the fit bar at {p.FitScore}.");
        }

        if (session.Meeting is not null)
        {
            return ("Send the follow-up that confirms the agenda and the one decision you want from the meeting.",
                "The meeting is on the calendar. Momentum drops if the note waits.");
        }

        if (p.IsExistingCustomer)
        {
            var open = MetaList(session, "sf-deals").FirstOrDefault() ?? dealName;
            return ($"Work the live deal {open}. Open with what is stuck, then offer one fix.",
                "Existing customers buy the next step on the open opportunity, not a new introduction.");
        }

        if (p.Interest == VendorFocus.Unknown)
        {
            return ("Ask whether Salesforce pipeline or Planview delivery hurts more, and stay on that one.",
                "A deal with no product focus cannot be coached or forecast.");
        }

        return ($"Ask what {p.Company} hoped {p.Interest} would change, then recommend one package.",
            "One pain, one package. Leave licensing for the second call.");
    }

    private static (string Coaching, string Pattern) Coach(ConversationSession session, string risk)
    {
        var p = session.Prospect;
        if (MetaList(session, "sf-lost-names").Count > 0)
        {
            return ("A top seller names the closed-lost deal and asks what changed. They do not pretend it is a fresh logo.",
                "Reopen with the last loss, not a new pitch.");
        }

        if (p.Qualification == QualificationStatus.Qualified && session.Meeting is null)
        {
            return ("A top seller books the meeting before they send a deck. The deck is the leave-behind, not the first move.",
                "Book first. Deck second.");
        }

        if (string.IsNullOrWhiteSpace(p.Timeline))
        {
            return ("A top seller asks for a date, not another feature. If there is no date, they stop adding slides.",
                "Date before features.");
        }

        if (string.IsNullOrWhiteSpace(session.CrmLeadId))
        {
            return ("A top seller writes the CRM note the same hour, while the buyer's words are still exact.",
                "CRM the same day.");
        }

        if (p.IsExistingCustomer)
        {
            return ("A top seller opens an existing account on the live deal. They do not re-introduce the company.",
                "Start on the open opportunity.");
        }

        if (risk == "high")
        {
            return ("A top seller treats high risk as one question, not a longer email. They want a date or a no.",
                "One question on a risky deal.");
        }

        return ("A top seller picks one motion for the call and leaves the other product for later.",
            "One motion per call.");
    }

    private static string Draft(ConversationSession session, string dealName, string action)
    {
        var p = session.Prospect;
        var who = p.FullName ?? "there";
        var interest = p.Interest == VendorFocus.Unknown ? "the problem you described" : p.Interest.ToString();
        return $"Hi {who} — thanks for the time on {dealName}. The useful next step is: {action} I can keep this to {interest} and leave the rest for a later call.";
    }

    private static string RiskNote(ConversationSession session, string risk, string dealName)
    {
        var lost = MetaList(session, "sf-lost-names");
        if (lost.Count > 0)
        {
            return $"{dealName} still carries closed-lost {lost[0]}, so the risk is {risk} until someone asks what changed.";
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return "No company yet, so this is not a pipeline forecast.";
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Timeline))
        {
            return $"{dealName} has no date yet. Overall risk is {risk}.";
        }

        return $"{dealName} risk is {risk} from fit {session.Prospect.FitScore} and {session.Prospect.Qualification}.";
    }

    private static string MomentumNote(ConversationSession session, string momentum)
    {
        if (session.Meeting is not null)
        {
            return $"Momentum is {momentum} because a meeting is booked.";
        }

        if (session.Prospect.Qualification == QualificationStatus.Qualified)
        {
            return $"Momentum is {momentum} because the deal is qualified.";
        }

        return $"Momentum is {momentum} until a date or a meeting is on the deal.";
    }

    private static string? FirstDeal(ConversationSession session)
    {
        var names = MetaList(session, "sf-deals");
        return names.Count > 0 ? names[0] : null;
    }

    private static List<string> MetaList(ConversationSession session, string key)
    {
        var raw = session.Metadata.GetValueOrDefault(key);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
