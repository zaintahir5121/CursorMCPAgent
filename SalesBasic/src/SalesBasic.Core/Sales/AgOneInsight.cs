using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Sales Basic sells the AG ONE marketplace and can also discuss Salesforce and Planview listings.
/// </summary>
public static class AgOneInsight
{
    public static string? For(string? message, ProspectProfile prospect)
    {
        if (AgOneCatalog.Mentions(message))
        {
            return "AG ONE sells the marketplace products named in the catalogue notes. A ready buyer goes to the sales team for the quote and the next step.";
        }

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
