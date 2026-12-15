using System.Text;
using System.Text.RegularExpressions;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Tenant;

/// <summary>
/// Customer bridge agent: admin consent on Salesforce/Planview → MCP tools → company LLM → chat reply.
/// Passwords are entered only on the vendor login page; SalesBasic stores OAuth refresh tokens for MCP.
/// </summary>
public sealed class TenantInsightsAgent(
    ICustomerConnectionStore connections,
    ITenantMcpBridge mcpBridge,
    IRagAnswerer rag,
    IIntegrationSettings settings) : IAgent
{
    public string Name => "tenant";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();

        if (IsConnectIntent(lower) || IsOrgInsightIntent(lower) || IsLiveCrmQuestion(lower) || IsMcpBridgeIntent(lower))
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
            sb.AppendLine(bridge.Answer);
            sb.AppendLine();
            var llmNote = bridge.UsedLlm
                ? "answered by company LLM"
                : $"MCP tool result only — {bridge.LlmSkipReason ?? "company LLM was not used"}";
            sb.AppendLine($"_MCP tools: {string.Join(", ", bridge.ToolsUsed.Select(t => $"`{t}`"))} · {llmNote}_");
            if (bridge.ToolResults.Any(t => !t.Ok))
            {
                sb.AppendLine();
                sb.AppendLine("**MCP errors (partial):**");
                foreach (var fail in bridge.ToolResults.Where(t => !t.Ok))
                {
                    sb.AppendLine($"• `{fail.ToolName}`: {fail.Error ?? fail.Summary}");
                }
            }
        }
        else
        {
            var ragAnswer = await rag.AnswerAsync(userMessage, DetectVendor(userMessage), ct);
            sb.AppendLine(RagFallbackHeading(ragAnswer.Mode, $"MCP did not return usable tenant data for `{key}`."));
            if (!string.IsNullOrWhiteSpace(bridge.LlmSkipReason))
            {
                sb.AppendLine($"_LLM note: {bridge.LlmSkipReason}_");
            }

            if (bridge.ToolResults.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("**What went wrong with MCP:**");
                foreach (var fail in bridge.ToolResults.Where(t => !t.Ok))
                {
                    sb.AppendLine($"• `{fail.ToolName}`: {fail.Error ?? fail.Summary}");
                }

                if (bridge.ToolResults.All(t => t.Ok))
                {
                    sb.AppendLine("• Tools ran but produced no answer the bridge could use.");
                }
            }
            else if (!bridge.Connected)
            {
                sb.AppendLine();
                sb.AppendLine("_No MCP connection for this customer key — Connect your Salesforce / Planview when you need live org data._");
            }

            sb.AppendLine();
            sb.AppendLine(ragAnswer.Answer);
            sb.AppendLine();
            sb.AppendLine(RagFallbackFooter(ragAnswer.Mode));
            sb.AppendLine();
            sb.AppendLine("I can still **book a meeting**, **email you a summary**, or **hand you to our sales team** (creates a Salesforce Lead/Contact).");
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Recommend,
            Reply = sb.ToString().Trim(),
            QuickReplies =
            [
                "Book a meeting",
                "Email me a summary",
                "Talk to sales",
                "Show my Accounts"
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
        sb.AppendLine($"**Advisory mode** for `{key}` — Salesforce/Planview MCP not connected yet.");
        sb.AppendLine("Admin signs in with email/password (or SSO) **on Salesforce/Planview**, clicks Allow, then chat routes questions through MCP + your LLM.");
        sb.AppendLine();
        if (sf is { AuthMode: ConnectionAuthMode.Demo } || pv is { AuthMode: ConnectionAuthMode.Demo })
        {
            sb.AppendLine("_A previous demo connection was ignored. Reconnect with real admin consent after setting OAuth credentials in appsettings.json._");
            sb.AppendLine();
        }

        sb.AppendLine(RagFallbackHeading(ragAnswer.Mode, "Connect Salesforce/Planview for live org rows."));
        sb.AppendLine();
        sb.AppendLine(ragAnswer.Answer);
        sb.AppendLine();
        sb.AppendLine(RagFallbackFooter(ragAnswer.Mode));
        sb.AppendLine();
        sb.AppendLine($"OAuth callback (from PublicBaseUrl): `{view.SalesforceCallbackUrl}`");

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
        if (needsConnect)
        {
            sb.AppendLine("**Live org data needs a connected customer tenant**");
            sb.AppendLine("I don't have Salesforce/Planview MCP linked for this chat yet, so I can't list your Accounts, Opportunities, or usage from a real org.");
            sb.AppendLine();
            sb.AppendLine("Tap **Connect your Salesforce** or **Connect your Planview** — the admin signs in on the vendor page (password never stored here), then I answer via MCP → company LLM.");
            sb.AppendLine();
            sb.AppendLine("Or I can **book a meeting**, **email a summary**, or **talk to sales** (creates a Salesforce Lead/Contact for our team).");
        }
        else
        {
            var ragAnswer = await rag.AnswerAsync(userMessage, DetectVendor(userMessage), ct);
            sb.AppendLine(RagFallbackHeading(ragAnswer.Mode, "No live tenant linked yet."));
            sb.AppendLine();
            sb.AppendLine(ragAnswer.Answer);
            sb.AppendLine();
            sb.AppendLine(RagFallbackFooter(ragAnswer.Mode));
            sb.AppendLine();
            sb.AppendLine("I can also book a meeting, email a summary, or hand you to sales.");
        }

        return new AgentResult
        {
            Agent = Name,
            NextStage = ConversationStage.Knowledge,
            ActiveGoal = SdrGoal.Engage,
            Reply = sb.ToString().Trim(),
            QuickReplies = needsConnect
                ? ["Connect your Salesforce", "Connect your Planview", "Book a meeting", "Talk to sales"]
                : ["Book a meeting", "Talk to sales", "What is Agentforce?", "Email me a summary"],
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
        sb.AppendLine("**SalesBasic MCP bridge — connect a customer**");
        sb.AppendLine("1. Configure Connected App / Planview OAuth + Azure OpenAI in `appsettings.json` (**SalesBasic** section), then restart the API.");
        sb.AppendLine("2. Customer admin clicks Connect → signs in with **email/password or SSO on Salesforce/Planview** → **Allow** (admin consent).");
        sb.AppendLine("3. SalesBasic stores only the OAuth refresh token (never the password).");
        sb.AppendLine("4. Ask anything about that org — **MCP tools** fetch data → **company LLM** answers (or MCP result if LLM is unavailable).");
        sb.AppendLine();
        if (!view.SalesforceConfigured && !view.PlanviewConfigured)
        {
            sb.AppendLine("**First:** set `SalesforceClientId` / `SalesforceClientSecret` (and Planview keys) in appsettings.json.");
            sb.AppendLine($"Salesforce callback to register: `{view.SalesforceCallbackUrl}`");
            sb.AppendLine($"Planview callback to register: `{view.PlanviewCallbackUrl}`");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine($"Salesforce app configured: {(view.SalesforceConfigured ? "yes" : "**no — edit appsettings.json**")}");
            sb.AppendLine($"Planview app configured: {(view.PlanviewConfigured ? "yes" : "**no — edit appsettings.json**")}");
            sb.AppendLine();
        }

        sb.AppendLine($"Customer key: **`{inferredKey}`**" + (string.IsNullOrWhiteSpace(email) ? "" : $" · login hint `{email}`"));
        sb.AppendLine();
        sb.AppendLine("**MCP ask-anything tools:** `salesforce_ask`, `planview_ask`, `tenant_mcp_ask` (+ health/fetch/snapshot). Endpoint: `/mcp`.");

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

    private static string RagFallbackHeading(string? mode, string contextNote) =>
        $"**Sales advisor** — {contextNote}";

    private static string RagFallbackFooter(string? mode) =>
        string.Equals(mode, "llm-general", StringComparison.OrdinalIgnoreCase)
            ? "_Answered with company GPT (no handbook match). Connect a tenant for live Accounts / Opportunities / usage._"
            : string.Equals(mode, "hybrid-rag", StringComparison.OrdinalIgnoreCase)
                ? "_Grounded in our knowledge base + company GPT._"
                : "_From our knowledge base when available._";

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
