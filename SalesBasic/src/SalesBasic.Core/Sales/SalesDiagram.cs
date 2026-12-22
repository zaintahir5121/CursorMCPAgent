using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// Picks a short diagram that matches what the buyer just asked.
/// The chat draws it under the answer.
/// </summary>
public static class SalesDiagram
{
    public static SalesDiagramView? For(string? message, string? agent)
    {
        if (agent is "guard" or "governance" or "handoff" or "survey")
        {
            return null;
        }

        var text = ProductNames.Canonical(message).ToLowerInvariant();
        if (text.Length == 0)
        {
            return null;
        }

        if (Contains(text, "ag one safe", "security", "compliance"))
        {
            return Diagram("safe", "How AG ONE Safe fits", "Security and compliance sit with AG ONE Safe.",
                Node("Your risk", "Security or compliance need"),
                Node("AG ONE Safe", "Security and compliance"),
                Node("Safer work", "The team follows the control"));
        }

        if (Contains(text, "ag one hire", "hiring", "recruit"))
        {
            return Diagram("hire", "How AG ONE Hire fits", "Hiring stays with AG ONE Hire.",
                Node("Open role", "A person to hire"),
                Node("AG ONE Hire", "Recruitment and talent"),
                Node("Hired", "The role is filled"));
        }

        if (Contains(text, "ag one work", "core hr", "employee lifecycle"))
        {
            return Diagram("work", "How AG ONE Work fits", "Core HR stays with AG ONE Work.",
                Node("Employee", "The person at work"),
                Node("AG ONE Work", "Core HR"),
                Node("Lifecycle", "Join, work, and leave"));
        }

        if (Contains(text, "ag one learn", "learning", "training"))
        {
            return Diagram("learn", "How AG ONE Learn fits", "Learning stays with AG ONE Learn.",
                Node("Team", "People who need training"),
                Node("AG ONE Learn", "Learning programs"),
                Node("Trained", "The course is done"));
        }

        if (Contains(text, "planview", "adaptivework", "portfolio"))
        {
            return Diagram("planview", "Where Planview sits", "Planview holds the plan and the work.",
                Node("Plan", "What the portfolio will do"),
                Node("Planview", "The work in one place"),
                Node("Delivery", "Teams carry the plan out"));
        }

        if (Contains(text, "salesforce", "sales cloud", "agentforce", "account", "contact", "lead"))
        {
            return Diagram("salesforce", "How the Salesforce records connect", "The account holds the contact.",
                Node("Lead", "The new buyer"),
                Node("Account", "The company"),
                Node("Contact", "The person on that account"));
        }

        if (Contains(text, "ag one", "marketplace", "recommend", "package", "diagram", "draw"))
        {
            return Diagram("marketplace", "AG ONE marketplace", "The buyer picks the product that matches the need.",
                Node("AG ONE Safe", "Security"),
                Node("AG ONE Hire", "Hiring"),
                Node("AG ONE Work", "Core HR"),
                Node("AG ONE Learn", "Learning"));
        }

        return null;
    }

    private static bool Contains(string text, params string[] terms) =>
        terms.Any(term => text.Contains(term, StringComparison.Ordinal));

    private static SalesDiagramView Diagram(string id, string title, string caption, params SalesDiagramNode[] nodes) => new()
    {
        Id = id,
        Title = title,
        Caption = caption,
        Nodes = nodes
    };

    private static SalesDiagramNode Node(string label, string detail) => new()
    {
        Label = label,
        Detail = detail
    };
}
