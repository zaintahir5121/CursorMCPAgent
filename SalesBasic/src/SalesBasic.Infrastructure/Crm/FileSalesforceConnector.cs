using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Core.Sales;

namespace SalesBasic.Infrastructure.Crm;

/// <summary>
/// Local stand-in for Salesforce Lead/Contact/Opportunity writes.
/// Swap for a real Salesforce Connected App / REST client in production.
/// </summary>
public sealed class FileSalesforceConnector : ICrmConnector
{
    private readonly string _root;
    private readonly SalesBasicOptions _options;
    private readonly ILogger<FileSalesforceConnector> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public FileSalesforceConnector(IOptions<SalesBasicOptions> options, ILogger<FileSalesforceConnector> logger)
    {
        _options = options.Value;
        _logger = logger;
        _root = Path.GetFullPath(_options.CrmStorePath);
        Directory.CreateDirectory(_root);
    }

    public async Task<CrmUpsertResult> UpsertProspectAsync(ConversationSession session, CancellationToken ct = default)
    {
        var plan = SalesUseCase.Detect(session);
        var leadId = session.CrmLeadId ?? $"00Q{Guid.NewGuid():N}"[..15].ToUpperInvariant();
        var accountId = plan?.CreateAccount == true
            ? (session.Prospect.SalesforceAccountId ?? $"001{Guid.NewGuid():N}"[..15].ToUpperInvariant())
            : session.Prospect.SalesforceAccountId;
        var opportunityId = plan?.CreateOpportunity == true
            ? (session.CrmOpportunityId ?? $"006{Guid.NewGuid():N}"[..15].ToUpperInvariant())
            : session.CrmOpportunityId;
        var createContact = plan?.CreateContact == true
                            || !string.IsNullOrWhiteSpace(session.Prospect.Email)
                            || (session.Prospect.EmployeeCount is >= 500 && !string.IsNullOrWhiteSpace(session.Prospect.Company));
        var contactId = createContact
            ? (session.Prospect.SalesforceContactId ?? $"003{Guid.NewGuid():N}"[..15].ToUpperInvariant())
            : null;
        var taskId = plan?.CreateTask == true
            ? (session.Metadata.GetValueOrDefault("sf-task") ?? $"00T{Guid.NewGuid():N}"[..15].ToUpperInvariant())
            : session.Metadata.GetValueOrDefault("sf-task");
        if (!string.IsNullOrWhiteSpace(accountId))
        {
            session.Prospect.SalesforceAccountId = accountId;
        }
        if (!string.IsNullOrWhiteSpace(contactId))
        {
            session.Prospect.SalesforceContactId = contactId;
        }
        if (!string.IsNullOrWhiteSpace(taskId))
        {
            session.Metadata["sf-task"] = taskId;
        }

        var record = new
        {
            UseCase = plan?.Id,
            LeadId = leadId,
            AccountId = accountId,
            ContactId = contactId,
            OpportunityId = opportunityId,
            TaskId = taskId,
            OpportunityName = plan?.OpportunityName,
            TaskSubject = plan?.TaskSubject,
            session.Prospect,
            session.Recommendation,
            session.Meeting,
            Qualification = session.LastQualification,
            Summary = session.HandoffSummary,
            Status = session.Meeting is null ? "Open - Not Contacted" : "Working - Contacted",
            Owner = session.Prospect.TargetAccountOwner ?? "Sales Queue",
            CreatedAt = DateTimeOffset.UtcNow,
            Source = "Sales Basic, the AG ONE agent",
            Headcount = session.Prospect.EmployeeCount,
            QualifiedLead = session.Prospect.EmployeeCount is >= 500
        };

        var path = Path.Combine(_root, $"{leadId}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(record, JsonOptions), ct);
        _logger.LogInformation("CRM upsert lead={LeadId} opportunity={OpportunityId}", leadId, opportunityId);

        return new CrmUpsertResult
        {
            LeadId = leadId,
            AccountId = accountId,
            ContactId = contactId,
            OpportunityId = opportunityId,
            TaskId = taskId,
            UseCase = plan?.Id,
            Status = "Created",
            Source = "local-file",
            PortalUrl = $"{_options.SalesforcePortalBaseUrl.TrimEnd('/')}/lightning/r/Lead/{leadId}/view"
        };
    }
}
