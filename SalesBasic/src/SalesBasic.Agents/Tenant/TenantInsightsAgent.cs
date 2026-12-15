using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Tenant;

/// <summary>
/// Tenant connect + live org Q&amp;A bridge.
/// Admins authenticate on Salesforce/Planview (email/password or SSO there) — SalesBasic never stores passwords.
/// After admin-consent OAuth, chat uses that customer's live REST APIs.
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

        if (IsConnectIntent(lower) || IsOrgInsightIntent(lower) || IsLiveCrmQuestion(lower))
        {
            return true;
        }

        // Once a tenant is bound, prefer live org answers over generic product RAG for CRM-ish asks
        if (HasBoundTenant(session) && (
                lower.Contains("account") || lower.Contains("contact") || lower.Contains("lead")
                || lower.Contains("opportunit") || lower.Contains("pipeline") || lower.Contains("org")
                || lower.Contains("crm") || lower.Contains("salesforce") || lower.Contains("planview")
                || lower.Contains("health") || lower.Contains("usage") || lower.Contains("license")
                || lower.Contains("show me") || lower.Contains("list ") || lower.Contains("how many")))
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
               || lower.Contains("advisory")
               || lower.Contains("bind tenant")
               || lower.Contains("use connected");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        CaptureSignals(session, userMessage);
        var lower = userMessage.ToLowerInvariant();
        var key = await ResolveCustomerKeyAsync(session, userMessage, ct);
        var view = settings.GetPublicView();

        if (IsConnectIntent(lower) || (string.IsNullOrWhiteSpace(key) && LooksLikeNeedsConnect(lower)))
        {
            return BuildConnectPrompt(session, userMessage, key, view);
        }

        if (string.IsNullOrWhiteSpace(key))
        {
            return await AdvisoryOnlyAsync(session, userMessage, ct);
        }

        BindKey(session, key);

        var sf = await connections.FindAsync(TenantProvider.Salesforce, key, ct);
        var pv = await connections.FindAsync(TenantProvider.Planview, key, ct);
        var allowDemo = view.AllowDemoIntegrations;
        var sfLive = IsLiveConnection(sf, allowDemo);
        var pvLive = IsLiveConnection(pv, allowDemo);

        if (!sfLive && !pvLive)
        {
            return await AdvisoryWithConnectPromptAsync(session, userMessage, key, sf, pv, view, ct);
        }

        var sb = new StringBuilder();
        sb.AppendLine($"**Connected tenant bridge** for `{key}` — APIs via admin-consent OAuth (SalesBasic never stores your Salesforce/Planview password).");
        if (allowDemo && (sf?.AuthMode == ConnectionAuthMode.Demo || pv?.AuthMode == ConnectionAuthMode.Demo))
        {
            sb.AppendLine("_Demo integrations are enabled in this environment (tests/local only)._");
        }

        sb.AppendLine();
        sb.AppendLine($"• **Salesforce:** {(sfLive ? $"{sf!.Status} · `{sf.InstanceUrl}`" : "**not connected**")}");
        sb.AppendLine($"• **Planview:** {(pvLive ? $"{pv!.Status}" : "**not connected**")}");
        sb.AppendLine();

        if (sfLive && (WantsSalesforceInsight(lower) || IsLiveCrmQuestion(lower) || !WantsPlanviewInsight(lower)))
        {
            await AppendSalesforceLiveAsync(sb, session, key, lower, ct);
        }
        else if (WantsSalesforceInsight(lower) && !sfLive)
        {
            sb.AppendLine("_Salesforce is not connected for this customer — CRM fields unavailable._");
            sb.AppendLine();
        }

        if (pvLive && (WantsPlanviewInsight(lower) || !WantsSalesforceInsight(lower)))
        {
            await AppendPlanviewLiveAsync(sb, session, key, ct);
        }
        else if (WantsPlanviewInsight(lower) && !pvLive)
        {
            sb.AppendLine("_Planview is not connected for this customer — health/purchased/usage unavailable._");
            sb.AppendLine();
        }

        // If neither intent matched but something is live, show a compact snapshot
        if (sfLive && !WantsSalesforceInsight(lower) && !IsLiveCrmQuestion(lower) && WantsPlanviewInsight(lower) == false)
        {
            // already covered by SF default above when !WantsPlanviewInsight
        }

        sb.AppendLine("**Also available:** product/licensing questions still use RAG knowledge alongside this live tenant data.");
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
                "Show my Accounts",
                "Show Opportunities",
                "Run SF health check",
                "What licenses do we have?"
            ],
            ConnectActions = actions,
            GuideUrl = "/connect-guide.html"
        };
    }

    private async Task AppendSalesforceLiveAsync(
        StringBuilder sb,
        ConversationSession session,
        string key,
        string lower,
        CancellationToken ct)
    {
        if (lower.Contains("health"))
        {
            var health = await salesforceLookup.HealthCheckAsync(key, ct);
            sb.AppendLine("**Salesforce health (live REST)**");
            if (!health.Healthy)
            {
                sb.AppendLine($"Status: {health.Status} — {health.Error}");
            }
            else
            {
                sb.AppendLine($"OK · user **{health.UserName ?? health.UserEmail}** · org {health.OrganizationName ?? health.OrganizationId}");
                sb.AppendLine($"Instance: `{health.InstanceUrl}` · {health.LatencyMs}ms");
                if (health.RecordCounts.Count > 0)
                {
                    sb.AppendLine("Counts: " + string.Join(" · ", health.RecordCounts.Select(kv => $"{kv.Key}={kv.Value}")));
                }
            }

            sb.AppendLine();
            return;
        }

        var resource =
            lower.Contains("contact") ? "contacts"
            : lower.Contains("opportunit") || lower.Contains("pipeline") ? "opportunities"
            : lower.Contains("lead") ? "leads"
            : lower.Contains("user") ? "users"
            : lower.Contains("account") || lower.Contains("crm") || lower.Contains("show me") || lower.Contains("list ")
              || lower.Contains("how many") || lower.Contains("salesforce") || IsLiveCrmQuestion(lower)
                ? "accounts"
                : null;

        if (resource is not null)
        {
            var fetch = await salesforceLookup.FetchAsync(key, resource, 10, ct);
            sb.AppendLine($"**Salesforce {resource} (live REST)**");
            if (!fetch.Ok)
            {
                sb.AppendLine(fetch.Error ?? fetch.Summary);
            }
            else
            {
                sb.AppendLine(fetch.Summary);
                var i = 1;
                foreach (var row in fetch.Records.Take(10))
                {
                    sb.AppendLine($"{i++}. **{row.Name}**{(string.IsNullOrWhiteSpace(row.Extra) ? "" : $" — {row.Extra}")}");
                }

                if (fetch.Records.Count == 0)
                {
                    sb.AppendLine("_No rows returned (org may be empty for this object)._");
                }
            }

            sb.AppendLine();
            return;
        }

        // Default connected SF: health counts + account lookup by email/company if known
        var snap = await salesforceLookup.GetSnapshotAsync(key, ct);
        sb.AppendLine("**Salesforce snapshot (live REST)**");
        sb.AppendLine(snap.Summary);
        if (snap.Health.Healthy && snap.Health.RecordCounts.Count > 0)
        {
            sb.AppendLine("Counts: " + string.Join(" · ", snap.Health.RecordCounts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        if (snap.Accounts.Count > 0)
        {
            sb.AppendLine("Sample accounts: " + string.Join(", ", snap.Accounts.Take(5).Select(a => a.Name)));
        }

        var sfCtx = await salesforceLookup.LookupAsync(session.Prospect.Email, session.Prospect.Company, key, ct);
        if (sfCtx.Found)
        {
            session.Prospect.SalesforceContextSummary = sfCtx.Summary;
            session.Prospect.SalesforceAccountId = sfCtx.AccountId;
            session.Prospect.Company ??= sfCtx.AccountName;
            sb.AppendLine();
            sb.AppendLine("**Matched CRM context:** " + sfCtx.Summary);
        }

        sb.AppendLine();
    }

    private async Task AppendPlanviewLiveAsync(StringBuilder sb, ConversationSession session, string key, CancellationToken ct)
    {
        var snapshot = await planview.GetSnapshotAsync(key, ct);
        session.Prospect.PlanviewCustomerKey = snapshot.CustomerKey;
        session.Prospect.PlanviewContextSummary = snapshot.Summary;
        session.Prospect.PlanviewTenantHealthy = snapshot.Health.Healthy;

        if (snapshot.Source == "none")
        {
            sb.AppendLine("**Planview:** not connected — no dummy SKUs/usage.");
            sb.AppendLine();
            return;
        }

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

        sb.AppendLine();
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
        sb.AppendLine($"**Advisory mode** for `{key}` — Salesforce/Planview tenants are **not connected** (no passwords stored here, no demo tokens).");
        sb.AppendLine();
        if (sf is { AuthMode: ConnectionAuthMode.Demo } || pv is { AuthMode: ConnectionAuthMode.Demo })
        {
            sb.AppendLine("_A previous demo connection was ignored. Reconnect with real admin consent after saving OAuth credentials in Settings._");
            sb.AppendLine();
        }

        sb.AppendLine("**From approved knowledge (RAG):**");
        sb.AppendLine(ragAnswer.Answer);
        sb.AppendLine();
        sb.AppendLine("Click **Connect Salesforce** → you’ll sign in with your email/password (or SSO) **on Salesforce’s page**, then click Allow. SalesBasic only stores the OAuth refresh token.");
        sb.AppendLine($"Settings callback: `{view.SalesforceCallbackUrl}`");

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
        var sb = new StringBuilder();
        sb.AppendLine("**Advisory mode** — answering from RAG knowledge only.");
        sb.AppendLine("No customer tenant is linked yet, so I will not invent Salesforce/Planview org data.");
        sb.AppendLine();
        sb.AppendLine(ragAnswer.Answer);
        sb.AppendLine();
        sb.AppendLine("**To bridge your org:** Connect Salesforce → sign in with your admin email/password on Salesforce → Allow. Then ask “show my accounts” or “run SF health check”.");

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
                          ?? session.Prospect.BoundCustomerKey
                          ?? (LooksLikeGmailTrial(lower) ? "gmail.com" : null)
                          ?? "my-org";

        if (!string.IsNullOrWhiteSpace(email))
        {
            session.Prospect.Email ??= email;
        }

        BindKey(session, inferredKey);

        var sb = new StringBuilder();
        sb.AppendLine("**Connect as an org bridge (recommended production path)**");
        sb.AppendLine("SalesBasic never collects or stores your Salesforce/Planview **password**.");
        sb.AppendLine("You sign in with email/password (or SSO) on **Salesforce’s / Planview’s secure login page**, then click **Allow** (admin consent). We keep only the OAuth refresh token for that customer.");
        sb.AppendLine();
        if (!view.SalesforceConfigured && !view.PlanviewConfigured)
        {
            sb.AppendLine("**First:** open **Settings** and paste your Salesforce Connected App / Planview OAuth Client ID & Secret.");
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

        sb.AppendLine("**Then** click Connect → enter your admin email/password on the vendor login → Allow.");
        sb.AppendLine($"Customer key: **`{inferredKey}`**" + (string.IsNullOrWhiteSpace(email) ? "" : $" · login hint `{email}`"));
        sb.AppendLine();
        sb.AppendLine("After connect, ask in chat: *show my accounts*, *list opportunities*, *run SF health check*, *what did we buy* (Planview).");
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
        Label = $"Connect {provider} (sign in on {provider}, then Allow)",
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
            BindKey(session, myDomain);
        }
    }

    private async Task<string?> ResolveCustomerKeyAsync(ConversationSession session, string message, CancellationToken ct)
    {
        var myDomain = ExtractSalesforceMyDomain(message);
        if (!string.IsNullOrWhiteSpace(myDomain))
        {
            return myDomain;
        }

        if (!string.IsNullOrWhiteSpace(session.Prospect.BoundCustomerKey))
        {
            return session.Prospect.BoundCustomerKey;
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

        // Auto-pick the most recent connected tenant (prefer real OAuth; allow demo when enabled)
        var allowDemo = settings.GetPublicView().AllowDemoIntegrations;
        var listed = (await connections.ListAsync(null, ct)).OrderByDescending(c => c.ConnectedAt).ToList();
        var live = listed.Where(c => c.AuthMode == ConnectionAuthMode.AdminConsentOAuth).ToList();
        if (live.Count == 0 && allowDemo)
        {
            live = listed.Where(c => c.AuthMode == ConnectionAuthMode.Demo).ToList();
        }

        var pick = live.FirstOrDefault(c => c.Provider == TenantProvider.Salesforce)
                   ?? live.FirstOrDefault(c => c.Provider == TenantProvider.Planview);
        return pick?.CustomerKey;
    }

    private static bool IsLiveConnection(CustomerTenantConnection? conn, bool allowDemo) =>
        conn is { AuthMode: ConnectionAuthMode.AdminConsentOAuth }
        || (allowDemo && conn is { AuthMode: ConnectionAuthMode.Demo });

    private static void BindKey(ConversationSession session, string key)
    {
        session.Prospect.BoundCustomerKey = key;
        session.Prospect.PlanviewCustomerKey = key;
        session.Metadata["domainHint"] = key;
        session.Metadata["boundCustomerKey"] = key;
    }

    private static bool HasBoundTenant(ConversationSession session) =>
        !string.IsNullOrWhiteSpace(session.Prospect.BoundCustomerKey)
        || !string.IsNullOrWhiteSpace(session.Prospect.PlanviewCustomerKey)
        || session.Metadata.ContainsKey("boundCustomerKey");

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

    private static bool IsLiveCrmQuestion(string lower) =>
        lower.Contains("show my accounts")
        || lower.Contains("show accounts")
        || lower.Contains("list accounts")
        || lower.Contains("fetch accounts")
        || lower.Contains("show contacts")
        || lower.Contains("list contacts")
        || lower.Contains("show opportunities")
        || lower.Contains("list opportunities")
        || lower.Contains("show leads")
        || lower.Contains("list leads")
        || lower.Contains("how many accounts")
        || lower.Contains("how many leads")
        || lower.Contains("how many opportunities")
        || lower.Contains("run sf health")
        || lower.Contains("salesforce health")
        || lower.Contains("sf health")
        || lower.Contains("full snapshot")
        || lower.Contains("org snapshot");

    private static bool LooksLikeNeedsConnect(string lower) =>
        lower.Contains("connect") || lower.Contains("link ") || lower.Contains("admin consent");

    private static bool WantsSalesforceInsight(string lower) =>
        lower.Contains("salesforce") || lower.Contains("crm") || lower.Contains("account")
        || lower.Contains("opportunity") || lower.Contains("lead") || lower.Contains("contact")
        || lower.Contains("pipeline") || lower.Contains("sf health") || IsLiveCrmQuestion(lower);

    private static bool WantsPlanviewInsight(string lower)
    {
        // Do not treat bare "SF health" as Planview
        if (lower.Contains("sf health") || lower.Contains("salesforce health") || lower.Contains("run sf health"))
        {
            return false;
        }

        return lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("purchased")
               || lower.Contains("usage") || lower.Contains("entitlement")
               || lower.Contains("planview health") || lower.Contains("tenant health")
               || lower.Contains("seat") || lower.Contains("ppm") || lower.Contains("bought") || lower.Contains("license");
    }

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
