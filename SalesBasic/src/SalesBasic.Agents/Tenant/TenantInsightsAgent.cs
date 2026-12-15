using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Tenant;

/// <summary>
/// Tenant connect + insights: Salesforce / Planview admin-consent OAuth,
/// health, purchased, usage — without requiring the user to say “use tenant”.
/// </summary>
public sealed class TenantInsightsAgent(
    IPlanviewTenantClient planview,
    ICustomerConnectionStore connections,
    ISalesforceCustomerLookup salesforceLookup) : IAgent
{
    public string Name => "tenant";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();

        if (IsConnectIntent(lower))
        {
            return true;
        }

        if (IsOrgInsightIntent(lower))
        {
            return true;
        }

        return lower.Contains("health check")
               || lower.Contains("healthcheck")
               || lower.Contains("what they bought")
               || lower.Contains("what we bought")
               || lower.Contains("what they use")
               || lower.Contains("what we use")
               || lower.Contains("entitlement")
               || lower.Contains("connected tenant")
               || lower.Contains("customer tenant")
               || lower.Contains("my domain")
               || lower.Contains("admin consent");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        CaptureSignals(session, userMessage);
        var lower = userMessage.ToLowerInvariant();
        var key = ResolveCustomerKey(session, userMessage);

        if (IsConnectIntent(lower) || string.IsNullOrWhiteSpace(key) && LooksLikeNeedsConnect(lower))
        {
            return BuildConnectPrompt(session, userMessage, key);
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            return BuildConnectPrompt(session, userMessage, null);
        }

        session.Prospect.PlanviewCustomerKey = key;
        session.Metadata["domainHint"] = key;

        var snapshot = await planview.GetSnapshotAsync(key, ct);
        session.Prospect.PlanviewCustomerKey = snapshot.CustomerKey;
        session.Prospect.PlanviewContextSummary = snapshot.Summary;
        session.Prospect.PlanviewTenantHealthy = snapshot.Health.Healthy;

        var sf = await connections.FindAsync(TenantProvider.Salesforce, key, ct);
        var pv = await connections.FindAsync(TenantProvider.Planview, key, ct);

        // Also try Salesforce CRM enrich for natural questions about accounts / opps
        SalesforceCustomerContext? sfCtx = null;
        if (WantsSalesforceInsight(lower) || sf is not null)
        {
            sfCtx = await salesforceLookup.LookupAsync(
                session.Prospect.Email,
                session.Prospect.Company,
                key,
                ct);
            if (sfCtx.Found)
            {
                session.Prospect.SalesforceContextSummary = sfCtx.Summary;
                session.Prospect.SalesforceAccountId = sfCtx.AccountId;
                session.Prospect.Company ??= sfCtx.AccountName;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Here’s what I see for **`{key}`** (no passwords — admin consent only).");
        sb.AppendLine();
        sb.AppendLine($"• **Salesforce:** {(sf is null ? "not connected yet" : $"{sf.Status} · {sf.AuthMode}")}");
        sb.AppendLine($"• **Planview:** {(pv is null ? "not connected yet (sample data used when available)" : $"{pv.Status} · {pv.AuthMode}")}");
        sb.AppendLine();

        if (sfCtx?.Found == true)
        {
            sb.AppendLine("**Salesforce CRM context**");
            sb.AppendLine(sfCtx.Summary);
            sb.AppendLine();
        }
        else if (WantsSalesforceInsight(lower) && sf is null)
        {
            sb.AppendLine("_Salesforce org isn’t linked yet — use the connect button below (admin consent with your Gmail trial login)._\n");
        }

        if (WantsPlanviewInsight(lower) || pv is not null || snapshot.Found)
        {
            sb.AppendLine($"**Planview health:** {(snapshot.Health.Healthy ? "Healthy" : snapshot.Health.Status)} · {snapshot.Health.LatencyMs}ms · `{snapshot.Health.Source}`");
            foreach (var check in snapshot.Health.Checks.Take(4))
            {
                sb.AppendLine($"  – {check}");
            }

            sb.AppendLine();
            sb.AppendLine("**Purchased**");
            if (snapshot.Purchased.Count == 0)
            {
                sb.AppendLine("_No entitlements yet — connect Planview admin consent, or ask anything else while we use public knowledge._");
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
        }

        sb.AppendLine();
        sb.AppendLine("Ask me anything next — product questions, licensing, or expansion — I route automatically.");

        var actions = BuildConnectActions(key, session.Prospect.Email, session.Prospect.Company);
        if (sf is not null && pv is not null)
        {
            actions = [];
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Recommend,
            Reply = sb.ToString().Trim(),
            QuickReplies =
            [
                "What licenses do we have?",
                "Ask about Agentforce",
                "Recommend a package",
                "Book a meeting",
                "How do I connect my org?"
            ],
            ConnectActions = actions,
            GuideUrl = "/connect-guide.html"
        };
    }

    private AgentResult BuildConnectPrompt(ConversationSession session, string userMessage, string? key)
    {
        var lower = userMessage.ToLowerInvariant();
        var email = session.Prospect.Email
                    ?? ExtractEmail(userMessage)
                    ?? (LooksLikeGmailTrial(lower) ? null : null);
        var inferredKey = key
                          ?? InferDomain(email)
                          ?? session.Metadata.GetValueOrDefault("domainHint")
                          ?? (LooksLikeGmailTrial(lower) ? "gmail.com" : null)
                          ?? "my-org";

        if (!string.IsNullOrWhiteSpace(email))
        {
            session.Prospect.Email ??= email;
        }

        session.Metadata["domainHint"] = inferredKey;
        session.Prospect.PlanviewCustomerKey ??= inferredKey;

        var wantsSf = lower.Contains("salesforce") || lower.Contains("crm") || LooksLikeGmailTrial(lower) ||
                      (!lower.Contains("planview") && IsConnectIntent(lower));
        var wantsPv = lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("ppm");

        var sb = new StringBuilder();
        sb.AppendLine("I can link your **customer tenant with admin consent** — we never store passwords.");
        sb.AppendLine();
        sb.AppendLine("**How it works**");
        sb.AppendLine("1. You (or the org admin) click **Connect** below");
        sb.AppendLine("2. Sign in at Salesforce / Planview and approve the app once");
        sb.AppendLine("3. I store a per-customer refresh token and use it for CRM / health / purchased / usage");
        sb.AppendLine();
        if (LooksLikeGmailTrial(lower) || (email?.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) == true))
        {
            sb.AppendLine("**Your Salesforce Gmail trial**");
            sb.AppendLine("• Login hint = your `@gmail.com` username for the trial org");
            sb.AppendLine("• Customer key = your Salesforce **My Domain** (Setup → My Domain), or use `gmail.com` for demo");
            sb.AppendLine("• Full walkthrough: [Connect guide](/connect-guide.html#salesforce)");
            sb.AppendLine();
        }

        sb.AppendLine($"I'll use customer key **`{inferredKey}`**" +
                      (string.IsNullOrWhiteSpace(email) ? "." : $" and login hint **`{email}`**."));
        sb.AppendLine();
        sb.AppendLine("After connecting, ask naturally — e.g. *what did we buy?* or *show Account opportunities* — no need to say “use Salesforce tenant”.");

        var actions = new List<TenantConnectAction>();
        if (wantsSf || (!wantsPv && !wantsSf))
        {
            actions.Add(new TenantConnectAction
            {
                Provider = "Salesforce",
                Label = "Connect Salesforce (admin consent)",
                CustomerKey = inferredKey,
                CustomerName = session.Prospect.Company ?? inferredKey,
                LoginHint = email,
                StartPath = "/api/connections/salesforce/start"
            });
        }

        if (wantsPv || (!wantsPv && !wantsSf))
        {
            actions.Add(new TenantConnectAction
            {
                Provider = "Planview",
                Label = "Connect Planview (admin consent)",
                CustomerKey = inferredKey,
                CustomerName = session.Prospect.Company ?? inferredKey,
                LoginHint = email,
                StartPath = "/api/connections/planview/start"
            });
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies =
            [
                "Connect Salesforce",
                "Connect Planview",
                "Open connect guide",
                "What is Agentforce?",
                "Book a meeting"
            ],
            ConnectActions = actions,
            GuideUrl = "/connect-guide.html"
        };
    }

    private static IReadOnlyList<TenantConnectAction> BuildConnectActions(string key, string? email, string? company) =>
    [
        new()
        {
            Provider = "Salesforce",
            Label = "Connect Salesforce",
            CustomerKey = key,
            CustomerName = company ?? key,
            LoginHint = email,
            StartPath = "/api/connections/salesforce/start"
        },
        new()
        {
            Provider = "Planview",
            Label = "Connect Planview",
            CustomerKey = key,
            CustomerName = company ?? key,
            LoginHint = email,
            StartPath = "/api/connections/planview/start"
        }
    ];

    private static void CaptureSignals(ConversationSession session, string message)
    {
        var email = ExtractEmail(message);
        if (!string.IsNullOrWhiteSpace(email))
        {
            session.Prospect.Email ??= email;
            if (!session.Metadata.ContainsKey("domainHint"))
            {
                var domain = InferDomain(email);
                if (!string.IsNullOrWhiteSpace(domain))
                {
                    session.Metadata["domainHint"] = domain;
                }
            }
        }

        var myDomain = ExtractSalesforceMyDomain(message);
        if (!string.IsNullOrWhiteSpace(myDomain))
        {
            session.Metadata["domainHint"] = myDomain;
            session.Prospect.PlanviewCustomerKey = myDomain;
        }
    }

    private static string? ResolveCustomerKey(ConversationSession session, string message)
    {
        var myDomain = ExtractSalesforceMyDomain(message);
        if (!string.IsNullOrWhiteSpace(myDomain))
        {
            return myDomain;
        }

        if (!string.IsNullOrWhiteSpace(session.Prospect.PlanviewCustomerKey))
        {
            return session.Prospect.PlanviewCustomerKey;
        }

        if (session.Metadata.TryGetValue("domainHint", out var hint) && !string.IsNullOrWhiteSpace(hint))
        {
            return hint;
        }

        var fromEmail = InferDomain(session.Prospect.Email ?? ExtractEmail(message));
        if (!string.IsNullOrWhiteSpace(fromEmail))
        {
            return fromEmail;
        }

        if (!string.IsNullOrWhiteSpace(session.Prospect.Company) &&
            session.Prospect.Company.Contains('.', StringComparison.Ordinal))
        {
            return session.Prospect.Company.Trim().ToLowerInvariant();
        }

        return null;
    }

    private static bool IsConnectIntent(string lower) =>
        lower.Contains("connect salesforce")
        || lower.Contains("connect planview")
        || lower.Contains("connect my org")
        || lower.Contains("connect my tenant")
        || lower.Contains("connect tenant")
        || lower.Contains("connect customer")
        || lower.Contains("link salesforce")
        || lower.Contains("link planview")
        || lower.Contains("link my org")
        || lower.Contains("admin consent")
        || lower.Contains("how do i connect")
        || lower.Contains("how to connect")
        || lower.Contains("oauth")
        || lower.Contains("open connect guide")
        || (lower.Contains("connect") && (lower.Contains("salesforce") || lower.Contains("planview") || lower.Contains("tenant") || lower.Contains("org") || lower.Contains("gmail")));

    private static bool IsOrgInsightIntent(string lower) =>
        lower.Contains("what we bought")
        || lower.Contains("what they bought")
        || lower.Contains("what did we buy")
        || lower.Contains("what did they buy")
        || lower.Contains("purchased")
        || lower.Contains("entitlement")
        || lower.Contains("seats")
        || lower.Contains("renewal")
        || lower.Contains("usage")
        || lower.Contains("health check")
        || lower.Contains("our licenses")
        || lower.Contains("our accounts")
        || lower.Contains("our opportunities")
        || lower.Contains("my org")
        || lower.Contains("my salesforce")
        || lower.Contains("my planview")
        || lower.Contains("customer org")
        || (lower.Contains("opportunity") && (lower.Contains("account") || lower.Contains("salesforce") || lower.Contains("crm")))
        || (lower.Contains("license") && (lower.Contains("we") || lower.Contains("our") || lower.Contains("bought") || lower.Contains("have")));

    private static bool LooksLikeNeedsConnect(string lower) =>
        lower.Contains("connect") || lower.Contains("link ") || lower.Contains("admin consent");

    private static bool WantsSalesforceInsight(string lower) =>
        lower.Contains("salesforce")
        || lower.Contains("crm")
        || lower.Contains("account")
        || lower.Contains("opportunity")
        || lower.Contains("lead")
        || lower.Contains("contact");

    private static bool WantsPlanviewInsight(string lower) =>
        lower.Contains("planview")
        || lower.Contains("adaptivework")
        || lower.Contains("purchased")
        || lower.Contains("usage")
        || lower.Contains("entitlement")
        || lower.Contains("health")
        || lower.Contains("seat")
        || lower.Contains("ppm")
        || lower.Contains("bought")
        || lower.Contains("license");

    private static bool LooksLikeGmailTrial(string lower) =>
        lower.Contains("gmail")
        || lower.Contains("trial account")
        || lower.Contains("developer edition")
        || lower.Contains("salesforce trial");

    private static string? ExtractEmail(string message)
    {
        var m = Regex.Match(message, @"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase);
        return m.Success ? m.Value : null;
    }

    private static string? ExtractSalesforceMyDomain(string message)
    {
        var m = Regex.Match(
            message,
            @"([a-z0-9-]+)\.(?:my|develop\.my)\.salesforce\.com",
            RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    private static string? InferDomain(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return null;
        }

        return email.Split('@')[^1].Trim().ToLowerInvariant();
    }
}
