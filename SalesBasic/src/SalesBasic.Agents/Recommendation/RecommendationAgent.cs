using System.Text;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Recommendation;

public sealed class RecommendationAgent(
    ICatalogueService catalogue,
    IPriceGuard priceGuard,
    ILogger<RecommendationAgent> logger) : IAgent
{
    public string Name => "recommendation";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        return session.Stage is ConversationStage.Recommendation
               || lower.Contains("recommend")
               || lower.Contains("package")
               || lower.Contains("what should we buy")
               || lower.Contains("best option");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        if (session.Prospect.Interest == VendorFocus.Unknown)
        {
            return new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Discovery,
                Reply = "Before I recommend a package, which platform matters most right now?",
                QuickReplies = ["Salesforce", "Planview", "Both Salesforce & Planview"]
            };
        }

        var skus = await catalogue.RecommendAsync(session.Prospect, ct);
        var top = skus.FirstOrDefault();
        if (top is null)
        {
            return new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Recommendation,
                Reply = "I couldn't match a catalogue package yet. Share your company size or primary pain point and I'll try again.",
                QuickReplies = ["Need Salesforce licenses & implementation", "Need Planview PPM / AdaptiveWork", "Talk to sales"]
            };
        }

        var recommendation = new RecommendationResult
        {
            PackageId = top.Id,
            Title = top.Name,
            Vendor = top.Vendor,
            Summary = top.Description,
            ListPriceMonthly = top.ListPriceMonthly,
            Currency = top.Currency,
            WhyFit =
            [
                $"Aligned to {session.Prospect.Interest} interest",
                string.IsNullOrWhiteSpace(session.Prospect.PainPoint)
                    ? "Covers common partner license + service needs"
                    : $"Maps to your stated need: {Trim(session.Prospect.PainPoint, 80)}",
                "Public catalogue pricing only — sales confirms final quote"
            ],
            NextSteps =
            [
                "Review licensing notes",
                "Connect with Avantra sales for a scoped proposal",
                "Optional: create Salesforce lead + opportunity"
            ]
        };

        var guard = priceGuard.ValidateRecommendation(recommendation);
        if (!guard.Allowed)
        {
            logger.LogWarning("Price guard blocked recommendation {Sku}: {Reason}", top.Id, guard.Reason);
            recommendation.ListPriceMonthly = null;
            recommendation.Summary += " (List price withheld by price guard — sales will confirm.)";
        }

        session.Recommendation = recommendation;
        session.Prospect.FitScore = Math.Max(session.Prospect.FitScore, 55);

        var sb = new StringBuilder();
        sb.AppendLine($"Based on what you've shared, I recommend **{recommendation.Title}**.");
        sb.AppendLine();
        sb.AppendLine(recommendation.Summary);
        if (recommendation.ListPriceMonthly is decimal price)
        {
            sb.AppendLine();
            sb.AppendLine($"Catalogue list price: **{recommendation.Currency} {price:0.##}/user/month** (indicative, public catalogue).");
        }

        sb.AppendLine();
        sb.AppendLine("Why this fits:");
        foreach (var why in recommendation.WhyFit)
        {
            sb.AppendLine($"• {why}");
        }

        sb.AppendLine();
        sb.Append("I can walk through licensing details or connect you with our sales team to create a Salesforce opportunity.");

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Licensing,
            Recommendation = recommendation,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Licensing details", "Talk to sales", "Ask another question", "Compare options"]
        };
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max] + "…";
}
