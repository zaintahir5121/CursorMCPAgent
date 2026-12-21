using System.Text.RegularExpressions;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// A lead qualifies when the company has 500 or more people.
/// That is the bar for creating the Salesforce Contact.
/// </summary>
public static partial class QualifyLead
{
    public const int MinimumEmployees = 500;

    public static void Read(ProspectProfile prospect, string text)
    {
        var count = ReadEmployees(text);
        if (count is null)
        {
            return;
        }

        prospect.EmployeeCount = count;
        prospect.CompanySize = count >= MinimumEmployees
            ? "500+"
            : count >= 200
                ? "Mid-market"
                : "Small";
    }

    public static bool MeetsSize(ProspectProfile prospect) =>
        prospect.EmployeeCount is >= MinimumEmployees;

    public static int? ReadEmployees(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var range = RangePattern().Match(text);
        if (range.Success)
        {
            return null;
        }

        foreach (var match in CountPattern().Matches(text).Cast<Match>())
        {
            var raw = match.Groups.Cast<Group>().Skip(1).Select(g => g.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (int.TryParse((raw ?? "").Replace(",", ""), out var count) && count is >= 10 and <= 1_000_000)
            {
                return count;
            }
        }

        return null;
    }

    [GeneratedRegex(@"\b(\d{1,3}(?:,\d{3})+|\d{3,7})\s*\+|\b(\d{2,7})\s+plus\b|\b(\d{1,3}(?:,\d{3})+|\d{2,7})\s*(?:employees|people|staff|headcount|persons)\b|\b(?:size|headcount)\s*(?:is|of|:)?\s*(\d{2,7})\b", RegexOptions.IgnoreCase)]
    private static partial Regex CountPattern();

    [GeneratedRegex(@"\b\d{1,6}\s*(?:to|-)\s*\d{1,6}\b", RegexOptions.IgnoreCase)]
    private static partial Regex RangePattern();
}
