using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Sales Basic is the AG ONE agent. It grows sales on the products the customer already runs.
/// AG ONE product notes belong in the knowledge base; until they are there, the insight stays with Salesforce and Planview.
/// </summary>
public static class AgOneInsight
{
    public static string? For(string? message, ProspectProfile prospect)
    {
        var lower = message?.ToLowerInvariant() ?? "";
        var salesforce = lower.Contains("salesforce") || lower.Contains("agentforce") || lower.Contains("sales cloud")
                         || prospect.Interest is VendorFocus.Salesforce or VendorFocus.Both;
        var planview = lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("agileplace")
                       || lower.Contains("projectplace") || prospect.Interest is VendorFocus.Planview or VendorFocus.Both;
        if (!salesforce && !planview)
        {
            return null;
        }

        if (salesforce && planview)
        {
            return "AG ONE can help on both. On Salesforce that is the pipeline and the seller follow-up. On Planview that is the delivery work behind the deal. Sales Basic is the AG ONE agent, and it will use AG ONE notes from the knowledge base as soon as they are there.";
        }

        if (planview)
        {
            return "Your Planview work is where AG ONE can help: delivery dates, resources, and the portfolio view. Sales Basic is the AG ONE agent for that, and it will use AG ONE notes from the knowledge base as soon as they are there.";
        }

        return "Your Salesforce work is where AG ONE can help: the pipeline, the forecast, and the follow-up sellers already do in Salesforce. Sales Basic is the AG ONE agent for that, and it will use AG ONE notes from the knowledge base as soon as they are there.";
    }
}
