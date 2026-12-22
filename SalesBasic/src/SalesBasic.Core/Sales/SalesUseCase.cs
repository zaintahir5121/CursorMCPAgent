using SalesBasic.Core.Models;

namespace SalesBasic.Core.Sales;

/// <summary>
/// A sales conversation maps to one use case, and that use case decides
/// which Salesforce records Sales Basic creates.
/// </summary>
public sealed class SalesforceUseCasePlan
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public bool CreateLead { get; init; }
    public bool CreateAccount { get; init; }
    public bool CreateContact { get; init; }
    public bool CreateOpportunity { get; init; }
    public bool CreateTask { get; init; }
    public string OpportunityName { get; init; } = string.Empty;
    public string TaskSubject { get; init; } = string.Empty;
}

public static class SalesUseCase
{
    public static SalesforceUseCasePlan? Detect(ConversationSession session)
    {
        if (session.Prospect.Qualification == QualificationStatus.Disqualified
            || session.Stage == ConversationStage.Deflected
            || string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return null;
        }

        var company = session.Prospect.Company.Trim();
        var text = RecentBuyerText(session).Replace(company.ToLowerInvariant(), " ");
        var product = session.Recommendation?.Title;

        if (session.Stage is ConversationStage.Handoff or ConversationStage.Closed)
        {
            return Plan("sales-handoff", "Sales handoff", company, product, opportunity: true, task: "Follow up on the Sales Basic handoff");
        }

        var buyerCase = session.Metadata.GetValueOrDefault("buyer-case-ready") == "1"
            ? session.Metadata.GetValueOrDefault("buyer-case")
            : null;
        if (buyerCase == SalesBuyerCase.Quote)
        {
            return Plan("quote-request", "Quote request", company, product ?? session.Metadata.GetValueOrDefault("buyer-product"), opportunity: true, task: "Confirm the quote with the buyer");
        }

        if (buyerCase == SalesBuyerCase.Demo)
        {
            return Plan("demo-request", "Demo request", company, product ?? session.Metadata.GetValueOrDefault("buyer-product"), opportunity: true, task: "Prepare the demo");
        }

        if (buyerCase == SalesBuyerCase.Switch)
        {
            return Plan("tool-switch", "Switch from another tool", company, product ?? session.Metadata.GetValueOrDefault("buyer-tool"), opportunity: true, task: "Review the switch with the buyer");
        }

        if (buyerCase == SalesBuyerCase.Compare && session.Recommendation is not null)
        {
            return Plan("product-comparison", "Product comparison", company, product, opportunity: true, task: "Follow up on the product comparison");
        }

        if (session.Meeting is not null)
        {
            return Plan("meeting-booked", "Meeting booked", company, product, opportunity: session.Recommendation is not null, task: "Prepare for the booked sales meeting");
        }

        if (ContainsAny(text, "renewal", "renew", "subscription"))
        {
            return Plan("renewal", "Subscription renewal", company, product ?? "Subscription renewal", opportunity: true, task: "Review the renewal with the buyer");
        }

        if (ContainsAny(text, "support", "advisory", "managed service"))
        {
            return Plan("support", "Support and advisory", company, product, opportunity: false, task: "Follow up on the support request");
        }

        if (session.Prospect.IsExistingCustomer || ContainsAny(text, "expansion", "more seats", "upsell", "add seats"))
        {
            return Plan("expansion", "Licence expansion", company, product ?? "Licence expansion", opportunity: true, task: "Review the expansion with the account owner");
        }

        if (session.Recommendation is not null)
        {
            return Plan("recommended-package", "Recommended package", company, product, opportunity: true, task: null);
        }

        if (QualifyLead.MeetsSize(session.Prospect))
        {
            return Plan("qualified-buyer", "Qualified buyer", company, product, opportunity: false, task: null);
        }

        return null;
    }

    public static string Describe(SalesforceUseCasePlan plan, CrmUpsertResult crm)
    {
        var created = new List<string>();
        if (!string.IsNullOrWhiteSpace(crm.LeadId)) created.Add($"Lead `{crm.LeadId}`");
        if (!string.IsNullOrWhiteSpace(crm.AccountId)) created.Add($"Account `{crm.AccountId}`");
        if (!string.IsNullOrWhiteSpace(crm.ContactId)) created.Add($"Contact `{crm.ContactId}`");
        if (!string.IsNullOrWhiteSpace(crm.OpportunityId)) created.Add($"Opportunity `{crm.OpportunityId}`");
        if (!string.IsNullOrWhiteSpace(crm.TaskId)) created.Add($"Task `{crm.TaskId}`");
        var records = created.Count == 0 ? "no new CRM record" : string.Join(", ", created);
        var where = crm.Source == "salesforce-api" ? "Salesforce" : "the local CRM store";
        return $"{plan.Title}: created {records} in {where}.";
    }

    private static SalesforceUseCasePlan Plan(
        string id,
        string title,
        string company,
        string? product,
        bool opportunity,
        string? task) => new()
    {
        Id = id,
        Title = title,
        CreateLead = true,
        CreateAccount = true,
        CreateContact = true,
        CreateOpportunity = opportunity,
        CreateTask = !string.IsNullOrWhiteSpace(task),
        OpportunityName = string.IsNullOrWhiteSpace(product) ? $"{company} - {title}" : $"{company} - {product}",
        TaskSubject = task ?? string.Empty
    };

    private static string RecentBuyerText(ConversationSession session)
    {
        var recent = session.Messages
            .Where(message => message.Role == "user")
            .TakeLast(4)
            .Select(message => message.Content);
        return string.Join(" ", recent.Append(session.Prospect.PainPoint ?? string.Empty)).ToLowerInvariant();
    }

    private static bool ContainsAny(string text, params string[] phrases) =>
        phrases.Any(phrase => text.Contains(phrase, StringComparison.Ordinal));
}
