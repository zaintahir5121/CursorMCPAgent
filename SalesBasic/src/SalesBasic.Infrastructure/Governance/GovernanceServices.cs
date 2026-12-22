using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;

namespace SalesBasic.Infrastructure.Governance;

public sealed class BasicContentSafetyGate : IContentSafetyGate
{
    private static readonly string[] Blocked =
    [
        "bomb", "kill yourself", "credit card dump", "ransomware", "child sexual"
    ];

    public Task<(bool Allowed, string Reason)> EvaluateAsync(string text, CancellationToken ct = default)
    {
        var lower = text.ToLowerInvariant();
        foreach (var term in Blocked)
        {
            if (lower.Contains(term))
            {
                return Task.FromResult((false, $"Blocked by content safety ({term})"));
            }
        }

        if (ConversationGuard.IsRestricted(text))
        {
            return Task.FromResult((false, "Blocked by content safety"));
        }

        return Task.FromResult((true, "ok"));
    }
}

public sealed class CataloguePriceGuard(ICatalogueService catalogue) : IPriceGuard
{
    public (bool Allowed, string Reason) ValidateRecommendation(RecommendationResult recommendation)
    {
        if (recommendation.ListPriceMonthly is null)
        {
            return (true, "No price asserted");
        }

        if (!catalogue.IsListedPrice(recommendation.PackageId, recommendation.ListPriceMonthly.Value))
        {
            return (false, "Price does not match approved catalogue list price");
        }

        return (true, "Catalogue price verified");
    }
}

public sealed class TokenCostMonitor(IOptions<SalesBasicOptions> options) : ICostMonitor
{
    public GovernanceSnapshot Record(string operation, int promptTokens, int completionTokens)
    {
        var o = options.Value;
        var cost = (promptTokens / 1000m) * o.InputTokenCostPer1K
                   + (completionTokens / 1000m) * o.OutputTokenCostPer1K;

        return new GovernanceSnapshot
        {
            ContentSafe = true,
            PriceGuardPassed = true,
            EstimatedTokens = promptTokens + completionTokens,
            EstimatedCostUsd = Math.Round(cost, 6),
            Notes = operation
        };
    }
}
