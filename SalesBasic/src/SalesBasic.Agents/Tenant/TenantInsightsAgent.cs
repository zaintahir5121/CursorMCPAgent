using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Agents.Tenant;

/// <summary>
/// Customer bridge agent: admin consent on Salesforce/Planview → MCP tools → company LLM → chat reply.
/// Passwords are entered only on the vendor login page; SalesBasic stores OAuth refresh tokens for MCP.
/// </summary>
public sealed class TenantInsightsAgent(
    ICustomerConnectionStore connections,
    ITenantMcpBridge mcpBridge,
    IRagAnswerer rag,
    IIntegrationSettings settings,
    ISalesforceCustomerLookup salesforce,
    ISalesNotifier notifier) : IAgent
{
    public string Name => "tenant";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();

        if (IsSalesforceHealthAdviceIntent(lower) || IsConnectIntent(lower) || IsOrgInsightIntent(lower) || IsLiveCrmQuestion(lower) || IsMcpBridgeIntent(lower))
        {
            return true;
        }

        if (HasBoundTenant(session) && (
                lower.Contains("account") || lower.Contains("contact") || lower.Contains("lead")
                || lower.Contains("opportunit") || lower.Contains("pipeline") || lower.Contains("org")
                || lower.Contains("crm") || lower.Contains("salesforce") || lower.Contains("planview")
                || lower.Contains("health") || lower.Contains("usage") || lower.Contains("license")
                || lower.Contains("show me") || lower.Contains("list ") || lower.Contains("how many")
                || lower.Contains("mcp") || lower.Contains("ask ") || lower.Contains("tell me")
                || lower.Contains("what do we") || lower.Contains("what did we")
                || lower.Contains("our accounts") || lower.Contains("our opportunit")
                || lower.Contains("my accounts") || lower.Contains("my opportunit")))
        {
            return true;
        }

        return lower.Contains("health check")
               || lower.Contains("healthcheck")
               || lower.Contains("what they bought")
               || lower.Contains("what we bought")
               || lower.Contains("entitlement")
               || lower.Contains("connected tenant")
               || lower.Contains("admin consent")
               || lower.Contains("use connected");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        CaptureSignals(session, userMessage);
        var lower = userMessage.ToLowerInvariant();
        var key = await ResolveCustomerKeyAsync(session, userMessage, ct);
        var view = settings.GetPublicView();

        if (IsSalesforceHealthAdviceIntent(lower))
        {
            return await BuildHealthAdviceAsync(session, userMessage, key, ct);
        }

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
        if (string.IsNullOrWhiteSpace(session.Prospect.BoundProvider))
        {
            var who = sfLive ? "Salesforce" : pvLive ? "Planview" : null;
            if (!string.IsNullOrWhiteSpace(who))
            {
                session.Prospect.BoundProvider = who;
                session.Metadata["boundProvider"] = who;
            }
        }

        if (!sfLive && !pvLive)
        {
            return await AdvisoryWithConnectPromptAsync(session, userMessage, key, sf, pv, view, ct);
        }

        // Core path: MCP → company LLM; if MCP can't help → RAG sales-agent answer
        var preferred = session.Prospect.BoundProvider
                        ?? session.Metadata.GetValueOrDefault("boundProvider");
        var bridge = await mcpBridge.AnswerViaMcpAsync(key, userMessage, preferred, ct);

        var mcpUseful = bridge.Connected
                        && bridge.ToolResults.Count > 0
                        && bridge.ToolResults.Any(t => t.Ok)
                        && !string.IsNullOrWhiteSpace(bridge.Answer);

        var sb = new StringBuilder();
        if (mcpUseful)
        {
            sb.AppendLine(bridge.Answer.Trim());
            if (!bridge.Answer.Contains(key, StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine(SalesReplyStyle.TenantInvite(bridge.Provider ?? preferred, key));
            }

            sb.AppendLine();
            sb.AppendLine(bridge.UsedLlm
                ? $"_From your connected {bridge.Provider ?? "tenant"} via MCP._"
                : $"_MCP tool result · {bridge.LlmSkipReason ?? "company LLM was not used"}_");
        }
        else
        {
            var ragAnswer = await rag.AnswerAsync(userMessage, DetectVendor(userMessage), ct);
            sb.AppendLine(ragAnswer.Answer.Trim());
            sb.AppendLine(SalesReplyStyle.TenantInvite(preferred ?? bridge.Provider, key));
            if (bridge.ToolResults.Any(t => !t.Ok))
            {
                sb.AppendLine();
                sb.AppendLine("_The live pull did not complete. Ask again about Accounts, pipeline, health, or usage on this tenant._");
            }
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Recommend,
            Reply = sb.ToString().Trim(),
            QuickReplies =
            [
                "More details",
                "Show my Accounts",
                "Book a meeting",
                "Talk to sales"
            ],
            ConnectActions = [],
            GuideUrl = null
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
        sb.AppendLine(ragAnswer.Answer.Trim());
        sb.AppendLine();
        sb.AppendLine($"To discuss the live **{key}** org, connect Salesforce or Planview. The admin signs in on the vendor page — the password is never stored here — and grants admin consent.");
        if (!view.SalesforceConfigured && !view.PlanviewConfigured)
        {
            sb.AppendLine($"Callback to register: `{view.SalesforceCallbackUrl}`.");
        }
        if (sf is { AuthMode: ConnectionAuthMode.Demo } || pv is { AuthMode: ConnectionAuthMode.Demo })
        {
            sb.AppendLine();
            sb.AppendLine("_A previous demo connection was ignored. Reconnect with real admin consent after OAuth credentials are in appsettings.json._");
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Connect your Salesforce", "Connect your Planview", "Book a meeting", "Talk to sales"],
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
        var lower = userMessage.ToLowerInvariant();
        var needsConnect = LooksLikeNeedsConnect(lower)
                           || IsOrgInsightIntent(lower)
                           || IsLiveCrmQuestion(lower);

        var sb = new StringBuilder();
        var ragAnswer = await rag.AnswerAsync(userMessage, DetectVendor(userMessage), ct);
        sb.AppendLine(ragAnswer.Answer.Trim());
        if (needsConnect)
        {
            sb.AppendLine();
            sb.AppendLine("Connect **Salesforce** or **Planview** and I will discuss that tenant — Accounts, pipeline, health, and usage. The admin signs in on the vendor page; the password is never stored here.");
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = needsConnect
                ? ["Connect your Salesforce", "Connect your Planview", "More details", "Book a meeting"]
                : ["More details", "Recommend a package", "Book a meeting", "Talk to sales"],
            ConnectActions = needsConnect
                ?
                [
                    ConnectAction("Salesforce", "my-org", session),
                    ConnectAction("Planview", "my-org", session)
                ]
                : [],
            GuideUrl = needsConnect ? "/connect-guide.html" : null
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
        sb.AppendLine("**Answer**");
        sb.AppendLine("Connect the customer org and I can discuss that tenant with you — Accounts, pipeline, health, and what they bought.");
        sb.AppendLine();
        sb.AppendLine("- The admin signs in on Salesforce or Planview. The password is never stored here; we keep only the OAuth token after admin consent.");
        sb.AppendLine($"- Customer key: **`{inferredKey}`**" + (string.IsNullOrWhiteSpace(email) ? "" : $" · login hint `{email}`"));
        if (!view.SalesforceConfigured && !view.PlanviewConfigured)
        {
            sb.AppendLine($"- Register callbacks `{view.SalesforceCallbackUrl}` and `{view.PlanviewCallbackUrl}`, then set the client id and secret in appsettings.json.");
        }

        sb.AppendLine();
        sb.AppendLine("**Next:** Tap Connect Salesforce or Connect Planview, then ask about that org.");

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["Connect your Salesforce", "Connect your Planview", "Book a meeting", "Talk to sales"],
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
        Label = provider == "Planview" ? "Connect your Planview" : "Connect your Salesforce",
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

    private async Task<AgentResult> BuildHealthAdviceAsync(
        ConversationSession session,
        string userMessage,
        string? key,
        CancellationToken ct)
    {
        var allowDemo = settings.GetPublicView().AllowDemoIntegrations;
        var existing = session.Prospect.IsExistingCustomer;
        if (!string.IsNullOrWhiteSpace(key))
        {
            var sf = await connections.FindAsync(TenantProvider.Salesforce, key, ct);
            if (IsLiveConnection(sf, allowDemo))
            {
                var report = await salesforce.HealthCheckAsync(key, ct);
                var advice = SalesforceHealthAdvisor.Advise(report, existing || report.Healthy);
                await notifier.NotifyEventAsync(new SalesTeamAlert
                {
                    Kind = "health",
                    Title = $"Salesforce health · {report.CustomerKey}",
                    Body = string.Join(" ", advice.Problems.Take(2)),
                    SessionId = session.SessionId,
                    CustomerKey = key,
                    CustomerName = session.Prospect.Company
                }, ct);

                return new AgentResult
                {
                    Agent = Name,
                    NextStage = ConversationStage.Knowledge,
                    ActiveGoal = SdrGoal.Recommend,
                    Reply = advice.Reply,
                    QuickReplies = ["More details", "Book a meeting", "Show my Accounts", "Talk to sales"],
                    ConnectActions = []
                };
            }
        }

        var ragAnswer = await rag.AnswerAsync(userMessage, "salesforce", ct);
        var body = ragAnswer.Answer.Trim();
        var nextAt = body.LastIndexOf("**Next:**", StringComparison.OrdinalIgnoreCase);
        if (nextAt >= 0)
        {
            body = body[..nextAt].TrimEnd();
        }

        var reply = body
            + "\n\n**Next:** Connect Salesforce and I will read that tenant's health report, name the current problems, and say how we help.";
        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            Reply = reply.Trim(),
            QuickReplies = ["Connect your Salesforce", "More details", "Book a meeting", "Talk to sales"],
            ConnectActions = [ConnectAction("Salesforce", key ?? "my-org", session)],
            GuideUrl = "/connect-guide.html#salesforce"
        };
    }

    private static bool IsSalesforceHealthAdviceIntent(string lower) =>
        lower.Contains("current problem")
        || lower.Contains("what's wrong")
        || lower.Contains("what is wrong")
        || lower.Contains("whats wrong")
        || lower.Contains("how can you help")
        || lower.Contains("how we can help")
        || lower.Contains("health report")
        || (lower.Contains("problem") && lower.Contains("salesforce"))
        || (lower.Contains("health") && lower.Contains("salesforce") && !lower.Contains("planview"));

    private static bool IsConnectIntent(string lower) =>
        lower.Contains("connect salesforce")
        || lower.Contains("connect planview")
        || lower.Contains("connect my org")
        || lower.Contains("connect my tenant")
        || lower.Contains("connect tenant")
        || lower.Contains("connect customer")
        || lower.Contains("link salesforce")
        || lower.Contains("link planview")
        || lower.Contains("admin consent")
        || lower.Contains("how do i connect")
        || lower.Contains("how to connect")
        || lower.Contains("open settings")
        || lower.Contains("appsettings")
        || lower.Contains("open connect guide")
        || (lower.Contains("connect") && (lower.Contains("salesforce") || lower.Contains("planview") || lower.Contains("tenant") || lower.Contains("org") || lower.Contains("mcp") || lower.Contains("gmail")));

    private static bool IsMcpBridgeIntent(string lower) =>
        lower.Contains("mcp") || lower.Contains("bridge") || lower.Contains("tenant_mcp");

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
