using System.Text;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Tenant;

/// <summary>Answers Planview/Salesforce connected-tenant questions using admin-consent OAuth connections.</summary>
public sealed class TenantInsightsAgent(
    IPlanviewTenantClient planview,
    ICustomerConnectionStore connections) : IAgent
{
    public string Name => "tenant";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        return lower.Contains("health check")
               || lower.Contains("healthcheck")
               || lower.Contains("what they bought")
               || lower.Contains("what we bought")
               || lower.Contains("what they use")
               || lower.Contains("what we use")
               || lower.Contains("usage")
               || lower.Contains("entitlement")
               || lower.Contains("connected tenant")
               || lower.Contains("planview tenant")
               || lower.Contains("customer tenant")
               || (lower.Contains("planview") && (lower.Contains("license") || lower.Contains("bought") || lower.Contains("purchased")));
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var key = session.Prospect.PlanviewCustomerKey
                  ?? session.Metadata.GetValueOrDefault("domainHint")
                  ?? InferDomain(session.Prospect.Email)
                  ?? session.Prospect.Company
                  ?? "helixops.example";

        var snapshot = await planview.GetSnapshotAsync(key, ct);
        session.Prospect.PlanviewCustomerKey = snapshot.CustomerKey;
        session.Prospect.PlanviewContextSummary = snapshot.Summary;
        session.Prospect.PlanviewTenantHealthy = snapshot.Health.Healthy;

        var sf = await connections.FindAsync(TenantProvider.Salesforce, key, ct);
        var pv = await connections.FindAsync(TenantProvider.Planview, key, ct);

        var sb = new StringBuilder();
        sb.AppendLine($"**Connected tenant insights for `{key}`** (admin-consent OAuth — no passwords stored)");
        sb.AppendLine();
        sb.AppendLine($"• Salesforce connection: {(sf is null ? "not linked" : $"{sf.Status} · {sf.AuthMode}")}");
        sb.AppendLine($"• Planview connection: {(pv is null ? "not linked (using sample/demo if available)" : $"{pv.Status} · {pv.AuthMode}")}");
        sb.AppendLine();
        sb.AppendLine($"**Health:** {(snapshot.Health.Healthy ? "Healthy" : snapshot.Health.Status)} · {snapshot.Health.LatencyMs}ms · source `{snapshot.Health.Source}`");
        foreach (var check in snapshot.Health.Checks.Take(4))
        {
            sb.AppendLine($"  – {check}");
        }

        sb.AppendLine();
        sb.AppendLine("**Purchased**");
        if (snapshot.Purchased.Count == 0)
        {
            sb.AppendLine("_No entitlements found — connect Planview via admin consent on the Tenants panel._");
        }
        else
        {
            foreach (var e in snapshot.Purchased)
            {
                sb.AppendLine($"• {e.ProductName} (`{e.Sku}`) — {e.QuantityAssigned}/{e.QuantityPurchased} assigned · {e.Term}" +
                              (e.RenewalDate is null ? "" : $" · renews {e.RenewalDate:yyyy-MM-dd}"));
            }
        }

        sb.AppendLine();
        sb.AppendLine("**Usage (last 30 days)**");
        if (snapshot.Usage.Count == 0)
        {
            sb.AppendLine("_No usage metrics yet._");
        }
        else
        {
            foreach (var u in snapshot.Usage)
            {
                sb.AppendLine($"• {u.ProductName}: {u.Metric} = **{u.Value:0.##}** {u.Unit}");
            }
        }

        sb.AppendLine();
        sb.Append("_I can recommend expansion SKUs from under-used seats or open a meeting with the AM._");

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Recommend,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Recommend a package", "Book a meeting", "Talk to sales", "Ask about Salesforce"]
        };
    }

    private static string? InferDomain(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return null;
        }

        return email.Split('@')[^1];
    }
}
