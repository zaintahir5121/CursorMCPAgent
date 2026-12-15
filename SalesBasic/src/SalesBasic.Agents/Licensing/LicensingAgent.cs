using System.Text;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Licensing;

public sealed class LicensingAgent(ICatalogueService catalogue) : IAgent
{
    public string Name => "licensing";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        return session.Stage == ConversationStage.Licensing
               || lower.Contains("licensing")
               || lower.Contains("edition")
               || lower.Contains("sku")
               || lower.Contains("compare options")
               || lower.Contains("price");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var lower = userMessage.ToLowerInvariant();
        if (lower.Contains("compare"))
        {
            var all = await catalogue.RecommendAsync(session.Prospect, ct);
            var sb = new StringBuilder();
            sb.AppendLine("Here are catalogue options that match your profile:");
            sb.AppendLine();
            foreach (var sku in all.Take(4))
            {
                sb.AppendLine($"**{sku.Name}** — {sku.Currency} {sku.ListPriceMonthly:0.##}/user/mo");
                sb.AppendLine($"{sku.Description}");
                sb.AppendLine();
            }

            sb.Append("Prices are catalogue list only. Final commercial terms come from sales.");
            return new AgentResult
            {
                Agent = Name,
                NextStage = ConversationStage.Licensing,
                Reply = sb.ToString().Trim(),
                QuickReplies = ["Talk to sales", "Recommend a package", "Ask another question"]
            };
        }

        var focus = session.Recommendation;
        if (focus is null)
        {
            var skus = await catalogue.RecommendAsync(session.Prospect, ct);
            var top = skus.FirstOrDefault();
            if (top is not null)
            {
                focus = new RecommendationResult
                {
                    PackageId = top.Id,
                    Title = top.Name,
                    Vendor = top.Vendor,
                    Summary = top.Description,
                    ListPriceMonthly = top.ListPriceMonthly,
                    Currency = top.Currency
                };
                session.Recommendation = focus;
            }
        }

        var reply = focus is null
            ? "I can explain licensing once we pick a package. Want a recommendation first?"
            : $"**{focus.Title}** licensing notes:\n\n" +
              "• Sold as partner-managed licenses + optional implementation/service hours\n" +
              "• Catalogue list price is indicative and public-source only\n" +
              "• Enterprise volume, multi-year, and co-term terms require sales approval\n" +
              "• Salesforce + Planview dual-stack deals often include integration advisory\n\n" +
              "Ready for me to create a Salesforce lead/opportunity and notify our sales team?";

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Licensing,
            Recommendation = focus,
            Reply = reply,
            QuickReplies = ["Talk to sales", "Recommend a package", "Ask another question"]
        };
    }
}
