using System.Text.RegularExpressions;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Turns spoken and typed product names into the names the sales notes use.
/// "plan view", "plainview", "sales force", and "market place" become Planview, Salesforce, and marketplace.
/// </summary>
public static class ProductNames
{
    private static readonly (Regex Pattern, string Replacement)[] Aliases =
    [
        (Word(@"plain[\s\-]*view"), "planview"),
        (Word(@"plan[\s\-]*view"), "planview"),
        (Word(@"sales[\s\-]*force"), "salesforce"),
        (Word(@"agent[\s\-]*force"), "agentforce"),
        (Word(@"market[\s\-]*place"), "marketplace"),
        (Word(@"ag[\s\-]*one"), "ag one"),
        (Word(@"adaptive[\s\-]*work"), "adaptivework")
    ];

    public static string Canonical(string? message)
    {
        var text = message ?? string.Empty;
        foreach (var (pattern, replacement) in Aliases)
        {
            text = pattern.Replace(text, replacement);
        }

        return text;
    }

    private static Regex Word(string pattern) =>
        new(@"\b" + pattern + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
}
