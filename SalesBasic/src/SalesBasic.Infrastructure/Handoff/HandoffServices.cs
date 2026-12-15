using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Handoff;

public sealed class TeamsSalesNotifier(
    IHttpClientFactory httpClientFactory,
    IOptions<SalesBasicOptions> options,
    ILogger<TeamsSalesNotifier> logger) : ISalesNotifier
{
    public async Task NotifyAsync(HandoffPacket packet, CancellationToken ct = default)
    {
        var webhook = options.Value.TeamsWebhookUrl;
        var payload = new
        {
            type = "message",
            attachments = new[]
            {
                new
                {
                    contentType = "application/vnd.microsoft.card.adaptive",
                    content = new
                    {
                        schema = "http://adaptivecards.io/schemas/adaptive-card.json",
                        type = "AdaptiveCard",
                        version = "1.4",
                        body = new object[]
                        {
                            new { type = "TextBlock", weight = "Bolder", size = "Medium", text = packet.Slack?.Title ?? "SalesBasic AI SDR handoff" },
                            new { type = "TextBlock", text = $"Channel: {packet.Slack?.Channel ?? "#sales-inbound"}{(packet.Slack?.VipAlert == true ? " · VIP" : "")}", wrap = true },
                            new { type = "TextBlock", text = packet.Slack?.Body ?? packet.Summary, wrap = true },
                            new { type = "TextBlock", text = $"Lead: {packet.Crm?.LeadId} | Opportunity: {packet.Crm?.OpportunityId} | Meeting: {packet.Meeting?.MeetingId ?? "n/a"}", wrap = true }
                        }
                    }
                }
            }
        };

        var archive = Path.Combine(Path.GetFullPath(options.Value.AnalyticsPath), "teams-notifications");
        Directory.CreateDirectory(archive);
        await File.WriteAllTextAsync(
            Path.Combine(archive, $"{packet.SessionId}.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }),
            ct);

        if (string.IsNullOrWhiteSpace(webhook))
        {
            logger.LogInformation("Teams webhook not configured; archived notification for {SessionId}", packet.SessionId);
            return;
        }

        try
        {
            var client = httpClientFactory.CreateClient(nameof(TeamsSalesNotifier));
            var response = await client.PostAsJsonAsync(webhook, payload, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("Teams notify failed status={Status} session={SessionId} body={Body}",
                    response.StatusCode, packet.SessionId, body);
                return;
            }

            logger.LogInformation("Teams notify status={Status} session={SessionId}", response.StatusCode, packet.SessionId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Teams notify threw for session={SessionId}; archived payload retained", packet.SessionId);
        }
    }
}

public sealed class FileAnalyticsSink(IOptions<SalesBasicOptions> options, ILogger<FileAnalyticsSink> logger) : IAnalyticsSink
{
    public async Task PublishHandoffAsync(HandoffPacket packet, CancellationToken ct = default)
    {
        var root = Path.GetFullPath(Path.Combine(options.Value.AnalyticsPath, "powerbi"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "handoffs.jsonl");
        var line = JsonSerializer.Serialize(new
        {
            packet.SessionId,
            packet.Prospect.Company,
            packet.Prospect.Email,
            Interest = packet.Prospect.Interest.ToString(),
            Segment = packet.Prospect.Segment.ToString(),
            Qualification = packet.Prospect.Qualification.ToString(),
            packet.Prospect.FitScore,
            packet.Prospect.IsVipTargetAccount,
            Campaign = packet.Prospect.CampaignSource,
            PackageId = packet.Recommendation?.PackageId,
            MeetingId = packet.Meeting?.MeetingId,
            MeetingStart = packet.Meeting?.StartUtc,
            LeadId = packet.Crm?.LeadId,
            OpportunityId = packet.Crm?.OpportunityId,
            SlackChannel = packet.Slack?.Channel,
            packet.CreatedAt
        });
        await File.AppendAllTextAsync(path, line + Environment.NewLine, ct);
        logger.LogInformation("Analytics handoff appended for {SessionId}", packet.SessionId);
    }
}
