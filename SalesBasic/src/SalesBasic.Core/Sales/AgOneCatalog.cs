namespace SalesBasic.Core.Sales;

/// <summary>
/// Public AG ONE marketplace names the sales agent must recognise in a buyer question.
/// </summary>
public static class AgOneCatalog
{
    private static readonly string[] Names =
    [
        "ag one", "ag-one", "agone", "marketplace", "nexa",
        "ag one safe", "ag one hire", "ag one work", "ag one learn",
        "ag one dashboard", "ag one city", "ag one sales", "intelligent e-sign", "e-sign",
        "intelligent workforce", "talent augmentation", "ve digital", "learning programs",
        "microsoft 365", "m365"
    ];

    public static bool Mentions(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var lower = ProductNames.Canonical(message).ToLowerInvariant();
        return Names.Any(name => lower.Contains(name, StringComparison.Ordinal));
    }
}
