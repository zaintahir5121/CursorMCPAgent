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
            return "AG ONE can help on the Salesforce pipeline and the Planview delivery behind it.";
        }

        if (planview)
        {
            return "AG ONE can help with Planview delivery.";
        }

        return "AG ONE can help with the Salesforce pipeline.";
    }
}
