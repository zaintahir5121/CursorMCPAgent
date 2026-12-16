using System.Text;
using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Turns a Salesforce health-check report into the problems an existing customer has
/// and the help a seller can offer.
/// </summary>
public static class SalesforceHealthAdvisor
{
    public static SalesHealthAdvice Advise(SalesforceHealthReport report, bool existingCustomer)
    {
        var problems = new List<string>();
        var help = new List<string>();
        var accounts = Count(report, "Account");
        var contacts = Count(report, "Contact");
        var opportunities = Count(report, "Opportunity");
        var leads = Count(report, "Lead");

        if (!report.Healthy || report.Status is "NotConnected" or "AuthFailed" or "Error" or "DemoOnly")
        {
            problems.Add(string.IsNullOrWhiteSpace(report.Error)
                ? $"Salesforce health is {report.Status}."
                : report.Error!);
            help.Add("Reconnect the org with admin consent. Then I can read Accounts, pipeline, and users and tell you what to fix.");
        }

        if (report.LatencyMs > 1500)
        {
            problems.Add($"The Salesforce API responded in {report.LatencyMs} ms, which is slow for sellers in the org.");
            help.Add("We trim the calls the team waits on and put Agentforce in front of routine updates so the org feels faster.");
        }

        foreach (var check in report.Checks.Where(c => c.Contains("fail", StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add(check);
            help.Add("We correct the permission or object access behind that failed check.");
        }

        if (report.Healthy && accounts == 0)
        {
            problems.Add("No Accounts are visible. The org is connected, but there is no company record for sellers to work.");
            help.Add("We stand up the Sales Cloud account model and an inbound path so new companies land as Accounts.");
        }

        if (report.Healthy && leads >= 15 && opportunities * 5 < leads)
        {
            problems.Add($"Leads ({leads}) are not turning into Opportunities ({opportunities}).");
            help.Add("Agentforce qualifies those leads and books the meeting so pipeline does not sit in a queue.");
        }

        if (report.Healthy && opportunities > 0 && contacts == 0)
        {
            problems.Add($"There are {opportunities} Opportunities and no Contacts on them.");
            help.Add("We map the buying roles onto each deal so the forecast is not a single name.");
        }

        if (report.Healthy && accounts > 0 && opportunities == 0)
        {
            problems.Add($"The org has {accounts} Accounts and no open Opportunities.");
            help.Add("We build the pipeline motion on those Accounts: who owns the next step, and which deals Agentforce should prep.");
        }

        if (problems.Count == 0 && report.Healthy)
        {
            problems.Add("The health check is clean. The gap is adoption: sellers still do the work the org could do for them.");
            help.Add("We put Agentforce on the live Accounts and pipeline so prospecting, meeting prep, and updates happen in this org.");
            help.Add("A short working session with your admin shows which of those motions to turn on first.");
        }

        if (help.Count == 0)
        {
            help.Add("We review this health report with you and turn the failing checks into a short fix list.");
        }

        var who = existingCustomer ? "existing Salesforce customer" : "Salesforce org";
        var sb = new StringBuilder();
        sb.AppendLine("**Answer**");
        sb.AppendLine(existingCustomer
            ? $"I read the Salesforce health report for `{report.CustomerKey}` ({report.Status}). Here is what is in the way for this {who}, and how we help."
            : $"I read the Salesforce health report for `{report.CustomerKey}` ({report.Status}). Here is what it shows and how we would help.");
        sb.AppendLine();
        foreach (var problem in problems.Take(3))
        {
            sb.AppendLine($"- **Problem:** {problem}");
        }

        foreach (var item in help.Take(2))
        {
            sb.AppendLine($"- **How we help:** {item}");
        }

        if (report.RecordCounts.Count > 0)
        {
            var counts = string.Join(", ", report.RecordCounts.Select(kv => $"{kv.Key} {kv.Value}"));
            sb.AppendLine($"- Counts from the check: {counts}.");
        }

        sb.AppendLine();
        sb.AppendLine(existingCustomer
            ? "**Next:** Ask for more details on one problem, or book a working session on this tenant."
            : "**Next:** If this is your org, connect Salesforce and I will keep the advice tied to these counts.");

        return new SalesHealthAdvice
        {
            ExistingCustomer = existingCustomer,
            Status = report.Status,
            CustomerKey = report.CustomerKey,
            Problems = problems,
            HowWeHelp = help,
            Reply = sb.ToString().Trim()
        };
    }

    private static int Count(SalesforceHealthReport report, string name) =>
        report.RecordCounts.TryGetValue(name, out var value) ? value : 0;
}
