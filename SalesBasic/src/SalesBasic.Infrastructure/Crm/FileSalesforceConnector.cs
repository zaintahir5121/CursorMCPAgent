using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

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
        var leadId = session.CrmLeadId ?? $"00Q{Guid.NewGuid():N}"[..15].ToUpperInvariant();
        var opportunityId = session.Recommendation is null
            ? null
            : (session.CrmOpportunityId ?? $"006{Guid.NewGuid():N}"[..15].ToUpperInvariant());
        var contactId = string.IsNullOrWhiteSpace(session.Prospect.Email)
            ? null
            : $"003{Guid.NewGuid():N}"[..15].ToUpperInvariant();

        var record = new
        {
            LeadId = leadId,
            ContactId = contactId,
            OpportunityId = opportunityId,
            session.Prospect,
            session.Recommendation,
            Summary = session.HandoffSummary,
            Status = "Open - Not Contacted",
            Owner = "Sales Queue",
            CreatedAt = DateTimeOffset.UtcNow,
            Source = "SalesBasic Web Agent"
        };

        var path = Path.Combine(_root, $"{leadId}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(record, JsonOptions), ct);
        _logger.LogInformation("CRM upsert lead={LeadId} opportunity={OpportunityId}", leadId, opportunityId);

        return new CrmUpsertResult
        {
            LeadId = leadId,
            ContactId = contactId,
            OpportunityId = opportunityId,
            Status = "Created",
            PortalUrl = $"{_options.SalesforcePortalBaseUrl.TrimEnd('/')}/lightning/r/Lead/{leadId}/view"
        };
    }
}
