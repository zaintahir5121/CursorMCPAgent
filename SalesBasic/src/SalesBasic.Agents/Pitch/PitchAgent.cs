using System.Text;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Pitch;

/// <summary>Interactive product pitch — stitches pre-approved "slides" from knowledge + catalogue (Piper-style).</summary>
public sealed class PitchAgent(IKnowledgeSearch knowledge, ICatalogueService catalogue, IAccountGuideService guides) : IAgent
{
    public string Name => "pitch";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        return lower.Contains("pitch")
               || lower.Contains("presentation")
               || lower.Contains("show me slides")
               || lower.Contains("first-call")
               || lower.Contains("demo deck")
               || lower.Contains("interactive pitch");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var guide = session.Prospect.AccountGuideId is { } gid
            ? guides.GetById(gid)
            : guides.GetForSegment(session.Prospect.Segment);

        var vendor = session.Prospect.Interest switch
        {
            VendorFocus.Planview => "planview",
            VendorFocus.Both => null,
            _ => "salesforce"
        };

        var hits = await knowledge.SearchAsync(userMessage, vendor, 3, ct);
        var skus = await catalogue.RecommendAsync(session.Prospect, ct);
        var top = skus.FirstOrDefault();

        var sb = new StringBuilder();
        sb.AppendLine("**Interactive pitch** (pre-approved slides stitched for this chat):");
        sb.AppendLine();
        sb.AppendLine($"**Slide 1 — Why {session.Prospect.Company ?? "teams like yours"}**");
        sb.AppendLine(guide?.ValueProp ?? "Partner-led Salesforce + Planview path from interest to delivery.");
        sb.AppendLine();
        sb.AppendLine("**Slide 2 — Product proof**");
        foreach (var hit in hits.Take(2))
        {
            sb.AppendLine($"• {hit.Title}: {hit.Snippet}");
        }

        if (hits.Count == 0)
        {
            sb.AppendLine("• Salesforce Sales Cloud + Agentforce engagement patterns");
            sb.AppendLine("• Planview AdaptiveWork + Hub opportunity sync");
        }

        sb.AppendLine();
        sb.AppendLine("**Slide 3 — Recommended package**");
        sb.AppendLine(top is null
            ? "Share your interest (Salesforce / Planview / both) and I'll lock a catalogue package."
            : $"{top.Name} — {top.Currency} {top.ListPriceMonthly:0.##}/user/mo catalogue list.");
        sb.AppendLine();
        sb.AppendLine("**Slide 4 — Next step**");
        sb.Append(guide?.Cta ?? "Book a meeting with sales.");

        if (top is not null)
        {
            session.Recommendation = new RecommendationResult
            {
                PackageId = top.Id,
                Title = top.Name,
                Vendor = top.Vendor,
                Summary = top.Description,
                ListPriceMonthly = top.ListPriceMonthly,
                Currency = top.Currency,
                WhyFit = guide?.TalkingPoints.ToList() ?? [],
                NextSteps = ["Book a meeting", "Licensing details"]
            };
        }

        return new AgentResult
        {
            Agent = Name,
            ActiveGoal = SdrGoal.Recommend,
            NextStage = ConversationStage.Recommendation,
            Recommendation = session.Recommendation,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Book a meeting", "Licensing details", "Talk to sales", "Ask another question"]
        };
    }
}
