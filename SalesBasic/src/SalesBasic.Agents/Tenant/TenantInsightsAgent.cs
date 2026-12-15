using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Tenant;

/// <summary>
/// Tenant connect + insights.
/// Advisory mode (not connected): RAG / public knowledge only — never dummy CRM tokens.
/// Connected mode: live Salesforce/Planview APIs for that customer tenant.
/// </summary>
public sealed class TenantInsightsAgent(
    IPlanviewTenantClient planview,
    ICustomerConnectionStore connections,
    ISalesforceCustomerLookup salesforceLookup,
    IRagAnswerer rag,
    IIntegrationSettings settings) : IAgent
{
    public string Name => "tenant";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();

        if (IsConnectIntent(lower) || IsOrgInsightIntent(lower))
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
               || lower.Contains("admin consent")
               || lower.Contains("not connected")
               || lower.Contains("advisory");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        CaptureSignals(session, userMessage);
        var lower = userMessage.ToLowerInvariant();
        var key = ResolveCustomerKey(session, userMessage);
        var view = settings.GetPublicView();

        if (IsConnectIntent(lower) || (string.IsNullOrWhiteSpace(key) && LooksLikeNeedsConnect(lower)))
        {
            return BuildConnectPrompt(session, userMessage, key, view);
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            return await AdvisoryOnlyAsync(session, userMessage, ct);
        }

        session.Prospect.PlanviewCustomerKey = key;
        session.Metadata["domainHint"] = key;

        var sf = await connections.FindAsync(TenantProvider.Salesforce, key, ct);
        var pv = await connections.FindAsync(TenantProvider.Planview, key, ct);
        var sfLive = sf is { AuthMode: ConnectionAuthMode.AdminConsentOAuth };
        var pvLive = pv is { AuthMode: ConnectionAuthMode.AdminConsentOAuth };

        if (!sfLive && !pvLive)
        {
            return await AdvisoryWithConnectPromptAsync(session, userMessage, key, sf, pv, view, ct);
        }

        var snapshot = await planview.GetSnapshotAsync(key, ct);
        session.Prospect.PlanviewCustomerKey = snapshot.CustomerKey;
        session.Prospect.PlanviewContextSummary = snapshot.Summary;
        session.Prospect.PlanviewTenantHealthy = snapshot.Health.Healthy;

        SalesforceCustomerContext? sfCtx = null;
        if (sfLive || WantsSalesforceInsight(lower))
        {
            sfCtx = await salesforceLookup.LookupAsync(session.Prospect.Email, session.Prospect.Company, key, ct);
            if (sfCtx.Found)
            {
                session.Prospect.SalesforceContextSummary = sfCtx.Summary;
                session.Prospect.SalesforceAccountId = sfCtx.AccountId;
                session.Prospect.Company ??= sfCtx.AccountName;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine($"**Connected tenant mode** for `{key}` — live APIs (no demo tokens).");
        sb.AppendLine();
        sb.AppendLine($"• **Salesforce:** {(sfLive ? $"{sf!.Status} · real OAuth" : "**not connected**")}");
        sb.AppendLine($"• **Planview:** {(pvLive ? $"{pv!.Status} · real OAuth" : "**not connected**")}");
        sb.AppendLine();

        if (sfCtx?.Found == true)
        {
            sb.AppendLine("**Salesforce CRM (live)**");
            sb.AppendLine(sfCtx.Summary);
            sb.AppendLine();
        }
        else if (WantsSalesforceInsight(lower) && !sfLive)
        {
            sb.AppendLine("_Salesforce is not connected for this customer — CRM fields unavailable._");
            sb.AppendLine();
        }

        if (pvLive || WantsPlanviewInsight(lower))
        {
            if (!pvLive || snapshot.Source == "none")
            {
                sb.AppendLine("**Planview:** not connected — no dummy SKUs/usage.");
            }
            else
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
                    sb.AppendLine("_No entitlements returned from the live API._");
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
                    sb.AppendLine("_No usage metrics returned from the live API._");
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
        }

        sb.AppendLine("**You can also ask** product/licensing questions — those still use RAG advisory knowledge alongside this tenant data.");
        sb.AppendLine();
        sb.AppendLine("**With this tenant you can:**");
        foreach (var cap in view.CapabilitiesWhenConnected.Take(6))
        {
            sb.AppendLine($"• {cap}");
        }

        var actions = new List<TenantConnectAction>();
        if (!sfLive)
        {
            actions.Add(ConnectAction("Salesforce", key, session));
        }

        if (!pvLive)
        {
            actions.Add(ConnectAction("Planview", key, session));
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
                "Book a meeting"
            ],
            ConnectActions = actions,
            GuideUrl = "/connect-guide.html"
        };
    }

    private async Task<AgentResult> AdvisoryWithConnectPromptAsync(
        ConversationSession session,
        string userMessage,
        string key,
        CustomerTenantConnection? sf,
        CustomerTenantConnection? pv,
        IntegrationSettingsPublicView view,
        CancellationToken ct)
    {
        var ragAnswer = await rag.AnswerAsync(userMessage, DetectVendor(userMessage), ct);
        var sb = new StringBuilder();
        sb.AppendLine($"**Advisory mode** for `{key}` — Salesforce/Planview tenants are **not connected** (no demo tokens, no dummy CRM).");
        sb.AppendLine();
        if (sf is { AuthMode: ConnectionAuthMode.Demo } || pv is { AuthMode: ConnectionAuthMode.Demo })
        {
            sb.AppendLine("_A previous demo connection was ignored. Reconnect with real admin consent after saving OAuth credentials in Settings._");
            sb.AppendLine();
        }

        sb.AppendLine("**From approved knowledge (RAG):**");
        sb.AppendLine(ragAnswer.Answer);
        sb.AppendLine();
        sb.AppendLine("Connect the customer tenant to unlock live Accounts/Opportunities, Planview health, purchased SKUs, and usage.");
        sb.AppendLine($"Settings: configure apps first → callback `{view.SalesforceCallbackUrl}`");

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Connect Salesforce", "Connect Planview", "Open connect guide", "Ask another question"],
            ConnectActions =
            [
                ConnectAction("Salesforce", key, session),
                ConnectAction("Planview", key, session)
            ],
            GuideUrl = "/connect-guide.html"
        };
    }

    private async Task<AgentResult> AdvisoryOnlyAsync(ConversationSession session, string userMessage, CancellationToken ct)
    {
        var ragAnswer = await rag.AnswerAsync(userMessage, DetectVendor(userMessage), ct);
        var view = settings.GetPublicView();
        var sb = new StringBuilder();
        sb.AppendLine("**Advisory mode** — answering from RAG knowledge only.");
        sb.AppendLine("No customer tenant is linked, so I will not invent Salesforce/Planview org data.");
        sb.AppendLine();
        sb.AppendLine(ragAnswer.Answer);
        sb.AppendLine();
        sb.AppendLine("When you connect a tenant, I add live CRM + Planview health/purchased/usage to answers like this.");

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Connect Salesforce", "Connect Planview", "What is Agentforce?", "Open connect guide"],
            ConnectActions =
            [
                ConnectAction("Salesforce", "my-org", session),
                ConnectAction("Planview", "my-org", session)
            ],
            GuideUrl = "/connect-guide.html",
        };
    }

    private AgentResult BuildConnectPrompt(
        ConversationSession session,
        string userMessage,
        string? key,
        IntegrationSettingsPublicView view)
    {
        var lower = userMessage.ToLowerInvariant();
        var email = session.Prospect.Email ?? ExtractEmail(userMessage);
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

        var sb = new StringBuilder();
        sb.AppendLine("Connect a **real** customer tenant with admin consent — we never store passwords and we **never** issue demo access/refresh tokens.");
        sb.AppendLine();
        if (!view.SalesforceConfigured && !view.PlanviewConfigured)
        {
            sb.AppendLine("**First:** open **Settings** and paste your Salesforce Connected App / Planview OAuth credentials (you already registered the SF app — use its Consumer Key/Secret).");
            sb.AppendLine($"Salesforce callback to register: `{view.SalesforceCallbackUrl}`");
            sb.AppendLine($"Planview callback to register: `{view.PlanviewCallbackUrl}`");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine($"Salesforce app configured: {(view.SalesforceConfigured ? "yes" : "**no — save in Settings**")}");
            sb.AppendLine($"Planview app configured: {(view.PlanviewConfigured ? "yes" : "**no — save in Settings**")}");
            sb.AppendLine();
        }

        sb.AppendLine("**Then** click Connect below → sign in → Allow.");
        sb.AppendLine($"Customer key: **`{inferredKey}`**" + (string.IsNullOrWhiteSpace(email) ? "" : $" · login hint `{email}`"));
        sb.AppendLine();
        sb.AppendLine("Until connected I stay in **advisory mode** (RAG only). After connect I answer with that tenant’s live data too.");
        sb.AppendLine();
        sb.AppendLine("**Once connected you can:**");
        foreach (var cap in view.CapabilitiesWhenConnected)
        {
            sb.AppendLine($"• {cap}");
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Connect Salesforce", "Connect Planview", "Open connect guide", "Open settings"],
            ConnectActions =
            [
                ConnectAction("Salesforce", inferredKey, session, email),
                ConnectAction("Planview", inferredKey, session, email)
            ],
            GuideUrl = "/connect-guide.html"
        };
    }

    private static TenantConnectAction ConnectAction(string provider, string key, ConversationSession session, string? email = null) => new()
    {
        Provider = provider,
        Label = $"Connect {provider} (real admin consent)",
        CustomerKey = key,
        CustomerName = session.Prospect.Company ?? key,
        LoginHint = email ?? session.Prospect.Email,
        StartPath = provider == "Planview" ? "/api/connections/planview/start" : "/api/connections/salesforce/start"
    };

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

        return InferDomain(session.Prospect.Email ?? ExtractEmail(message));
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
        || lower.Contains("open settings")
        || lower.Contains("open connect guide")
        || (lower.Contains("connect") && (lower.Contains("salesforce") || lower.Contains("planview") || lower.Contains("tenant") || lower.Contains("org") || lower.Contains("gmail")));

    private static bool IsOrgInsightIntent(string lower) =>
        lower.Contains("what we bought")
        || lower.Contains("what they bought")
        || lower.Contains("what did we buy")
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
        || (lower.Contains("opportunity") && (lower.Contains("account") || lower.Contains("salesforce") || lower.Contains("crm")))
        || (lower.Contains("license") && (lower.Contains("we") || lower.Contains("our") || lower.Contains("bought") || lower.Contains("have")));

    private static bool LooksLikeNeedsConnect(string lower) =>
        lower.Contains("connect") || lower.Contains("link ") || lower.Contains("admin consent");

    private static bool WantsSalesforceInsight(string lower) =>
        lower.Contains("salesforce") || lower.Contains("crm") || lower.Contains("account")
        || lower.Contains("opportunity") || lower.Contains("lead") || lower.Contains("contact");

    private static bool WantsPlanviewInsight(string lower) =>
        lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("purchased")
        || lower.Contains("usage") || lower.Contains("entitlement") || lower.Contains("health")
        || lower.Contains("seat") || lower.Contains("ppm") || lower.Contains("bought") || lower.Contains("license");

    private static bool LooksLikeGmailTrial(string lower) =>
        lower.Contains("gmail") || lower.Contains("trial account") || lower.Contains("developer edition") || lower.Contains("salesforce trial");

    private static string? DetectVendor(string message)
    {
        var lower = message.ToLowerInvariant();
        if (lower.Contains("planview") || lower.Contains("adaptivework")) return "planview";
        if (lower.Contains("salesforce") || lower.Contains("agentforce") || lower.Contains("sales cloud")) return "salesforce";
        return null;
    }

    private static string? ExtractEmail(string message)
    {
        var m = Regex.Match(message, @"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase);
        return m.Success ? m.Value : null;
    }

    private static string? ExtractSalesforceMyDomain(string message)
    {
        var m = Regex.Match(message, @"([a-z0-9-]+)\.(?:my|develop\.my)\.salesforce\.com", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    private static string? InferDomain(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) return null;
        return email.Split('@')[^1].Trim().ToLowerInvariant();
    }
}
