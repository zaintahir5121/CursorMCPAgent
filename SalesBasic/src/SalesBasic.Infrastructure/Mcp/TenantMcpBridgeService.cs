using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using SalesBasic.Infrastructure.Ai;

namespace SalesBasic.Infrastructure.Mcp;

/// <summary>
/// Production bridge: connected-tenant MCP tools → company LLM → user-facing answer.
/// Chat and the /mcp server both use this surface so Salesforce/Planview data always flows through MCP.
/// </summary>
public sealed class TenantMcpBridgeService(
    ISalesforceCustomerLookup salesforce,
    IPlanviewTenantClient planview,
    ICustomerConnectionStore connections,
    IIntegrationSettings settings,
    IKnowledgeSearch knowledge,
    AzureOpenAiClient openAi,
    ILogger<TenantMcpBridgeService> logger) : ITenantMcpBridge
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static readonly string[] SalesforceTools =
    [
        "salesforce_ask",
        "salesforce_health",
        "salesforce_fetch",
        "salesforce_snapshot",
        "salesforce_lookup_customer"
    ];

    public static readonly string[] PlanviewTools =
    [
        "planview_ask",
        "planview_tenant_health",
        "planview_tenant_snapshot"
    ];

    public IReadOnlyList<string> ListSalesforceTools() => SalesforceTools;
    public IReadOnlyList<string> ListPlanviewTools() => PlanviewTools;

    public async Task<TenantMcpToolResult> InvokeToolAsync(
        string toolName,
        string customerKey,
        IReadOnlyDictionary<string, string?>? arguments = null,
        CancellationToken ct = default)
    {
        var name = (toolName ?? string.Empty).Trim().ToLowerInvariant();
        var key = (customerKey ?? string.Empty).Trim();
        arguments ??= new Dictionary<string, string?>();

        try
        {
            return name switch
            {
                "salesforce_health" => await SfHealthAsync(key, ct),
                "salesforce_fetch" => await SfFetchAsync(key, arguments.GetValueOrDefault("resource") ?? "accounts",
                    int.TryParse(arguments.GetValueOrDefault("limit"), out var lim) ? lim : 10, ct),
                "salesforce_snapshot" => await SfSnapshotAsync(key, ct),
                "salesforce_lookup_customer" => await SfLookupAsync(
                    arguments.GetValueOrDefault("email"),
                    arguments.GetValueOrDefault("company"),
                    key, ct),
                "planview_tenant_health" => await PvHealthAsync(key, ct),
                "planview_tenant_snapshot" => await PvSnapshotAsync(key, ct),
                "tenant_list_connections" => await ListConnectionsAsync(arguments.GetValueOrDefault("provider"), ct),
                _ => new TenantMcpToolResult
                {
                    ToolName = name,
                    CustomerKey = key,
                    Ok = false,
                    Error = $"Unknown MCP tool '{toolName}'.",
                    Summary = $"Unknown tool: {toolName}"
                }
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MCP tool {Tool} failed for {Customer}", name, key);
            return new TenantMcpToolResult
            {
                ToolName = name,
                CustomerKey = key,
                Ok = false,
                Error = ex.Message,
                Summary = $"Tool {name} failed: {ex.Message}"
            };
        }
    }

    public async Task<TenantMcpBridgeReply> AnswerViaMcpAsync(
        string customerKey,
        string userQuestion,
        string? preferredProvider = null,
        CancellationToken ct = default)
    {
        var key = customerKey.Trim();
        var lower = userQuestion.ToLowerInvariant();
        var view = settings.GetPublicView();
        var allowDemo = view.AllowDemoIntegrations;

        var sf = await connections.FindAsync(TenantProvider.Salesforce, key, ct);
        var pv = await connections.FindAsync(TenantProvider.Planview, key, ct);
        var sfLive = IsLive(sf, allowDemo);
        var pvLive = IsLive(pv, allowDemo);

        if (!sfLive && !pvLive)
        {
            return new TenantMcpBridgeReply
            {
                CustomerKey = key,
                Connected = false,
                Mode = "not-connected",
                Answer =
                    $"No Salesforce or Planview MCP connection for `{key}`. " +
                    "Have the customer admin Connect (sign in on Salesforce/Planview, then Allow). " +
                    "SalesBasic never stores that password — only the OAuth refresh token used by MCP tools.",
                ToolsUsed = []
            };
        }

        var tools = SelectTools(lower, preferredProvider, sfLive, pvLive);
        var results = new List<TenantMcpToolResult>();
        foreach (var tool in tools)
        {
            var args = BuildArgs(tool, lower, userQuestion);
            results.Add(await InvokeToolAsync(tool, key, args, ct));
        }

        var provider = preferredProvider
                       ?? (tools.Any(t => t.StartsWith("salesforce", StringComparison.Ordinal)) && sfLive ? "Salesforce"
                           : pvLive ? "Planview" : "Salesforce");

        var synthesized = await SynthesizeAsync(userQuestion, key, provider, results, ct);
        return new TenantMcpBridgeReply
        {
            CustomerKey = key,
            Provider = provider,
            Connected = true,
            Mode = synthesized.UsedLlm ? "mcp-llm" : "mcp-tool-result",
            ToolsUsed = tools,
            ToolResults = results,
            Answer = synthesized.Text,
            UsedLlm = synthesized.UsedLlm,
            ReturnedMcpToolResultDirectly = !synthesized.UsedLlm,
            LlmSkipReason = synthesized.LlmSkipReason
        };
    }

    private async Task<string> RelevantNotesAsync(string question, CancellationToken ct)
    {
        var hits = await knowledge.SearchAsync(question, null, 5, ct);
        var relevant = hits
            .Where(h => SalesReplyStyle.IsRelevantHit(question, h.Title, h.Snippet, h.Score))
            .Take(3)
            .ToList();
        if (relevant.Count == 0)
        {
            return "(none matched this question — answer from the tenant data and sales knowledge)";
        }

        return string.Join("\n\n", relevant.Select((h, i) => $"[{i + 1}] {h.Title}\n{h.Snippet}"));
    }

    private async Task<(string Text, bool UsedLlm, string? LlmSkipReason)> SynthesizeAsync(
        string question,
        string customerKey,
        string provider,
        IReadOnlyList<TenantMcpToolResult> results,
        CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new
        {
            customerKey,
            provider,
            tools = results.Select(r => new
            {
                r.ToolName,
                r.Ok,
                r.Summary,
                r.Error,
                payload = TryParseJson(r.PayloadJson)
            })
        }, JsonOpts);

        string? llmSkipReason = null;

        if (!openAi.IsConfigured)
        {
            llmSkipReason =
                "Company LLM is not configured. Set AzureOpenAiEndpoint, AzureOpenAiApiKey, and ChatDeployment in appsettings.json (SalesBasic section) or AZURE_OPENAI_* env vars. Showing MCP tool result below.";
        }
        else
        {
            var detailed = SalesReplyStyle.WantsMoreDetail(question);
            var notes = await RelevantNotesAsync(question, ct);
            var system = SalesReplyStyle.SystemPrompt(
                detailed,
                $"The customer has a connected {provider} tenant `{customerKey}`. Discuss that tenant using the MCP data. Also use approved notes when they match the question. If a tool failed, still answer what you can and say what to ask next on this tenant. Never invent rows that are not in the MCP data. Never ask for or repeat passwords.");
            var user = $"""
                Customer question: {question}
                Connected tenant: {provider} `{customerKey}`

                MCP data from that tenant:
                {payload}

                Approved notes (use only if they match the question):
                {notes}
                """;
            var llm = await openAi.ChatAsync(system, user, ct, detailed ? 640 : 360);
            if (!string.IsNullOrWhiteSpace(llm))
            {
                return (llm.Trim(), true, null);
            }

            llmSkipReason =
                "Company LLM is configured but returned no answer (empty response or Azure OpenAI call failed). Check deployment name, API key, and logs. Showing MCP tool result below.";
        }

        // LLM not hit → return MCP tool results directly, with exact reason shown first
        var sb = new StringBuilder();
        sb.AppendLine("⚠️ **Company LLM not used**");
        sb.AppendLine(llmSkipReason);
        sb.AppendLine();
        sb.AppendLine($"**MCP tool result** · `{customerKey}` · {provider}");
        sb.AppendLine();

        var anyOk = false;
        var anyFail = false;
        foreach (var r in results)
        {
            sb.AppendLine($"### MCP `{r.ToolName}` — {(r.Ok ? "OK" : "FAILED")}");
            if (!r.Ok)
            {
                anyFail = true;
                sb.AppendLine($"**What is wrong:** {r.Error ?? r.Summary}");
                if (!string.IsNullOrWhiteSpace(r.Summary) && !string.Equals(r.Summary, r.Error, StringComparison.Ordinal))
                {
                    sb.AppendLine(r.Summary);
                }
            }
            else
            {
                anyOk = true;
                sb.AppendLine(r.Summary);
                AppendReadablePayload(sb, r);
            }

            sb.AppendLine();
        }

        if (!anyOk && anyFail)
        {
            sb.AppendLine("**Nothing usable returned from MCP.** Fix the connection or tool error above, then ask again.");
        }
        else if (!anyOk && !anyFail)
        {
            sb.AppendLine("**No MCP tools ran.** Reconnect the tenant or ask a more specific Salesforce/Planview question.");
        }

        sb.AppendLine("_MCP data above is unprocessed by the company LLM. Configure Azure OpenAI to get a natural-language answer._");
        return (sb.ToString().Trim(), false, llmSkipReason);
    }

    private static void AppendReadablePayload(StringBuilder sb, TenantMcpToolResult result)
    {
        try
        {
            using var doc = JsonDocument.Parse(result.PayloadJson);
            var root = doc.RootElement;
            if (result.ToolName == "planview_tenant_snapshot")
            {
                if (TryGetProp(root, "purchased", "Purchased", out var purchased) && purchased.ValueKind == JsonValueKind.Array)
                {
                    sb.AppendLine();
                    sb.AppendLine("**Purchased**");
                    foreach (var e in purchased.EnumerateArray().Take(8))
                    {
                        var name = TryGetString(e, "productName", "ProductName") ?? "SKU";
                        sb.AppendLine($"• {name}");
                    }
                }

                if (TryGetProp(root, "usage", "Usage", out var usage) && usage.ValueKind == JsonValueKind.Array)
                {
                    sb.AppendLine();
                    sb.AppendLine("**Usage**");
                    foreach (var u in usage.EnumerateArray().Take(8))
                    {
                        var metric = TryGetString(u, "metric", "Metric") ?? "metric";
                        var value = TryGetProp(u, "value", "Value", out var v) ? v.ToString() : "";
                        sb.AppendLine($"• {metric} = {value}");
                    }
                }
            }

            if (result.ToolName == "salesforce_fetch"
                && TryGetProp(root, "records", "Records", out var records)
                && records.ValueKind == JsonValueKind.Array)
            {
                sb.AppendLine();
                var i = 1;
                foreach (var row in records.EnumerateArray().Take(10))
                {
                    var name = TryGetString(row, "name", "Name") ?? $"Row {i}";
                    sb.AppendLine($"{i++}. **{name}**");
                }
            }
        }
        catch
        {
            // payload already summarized
        }
    }

    private static bool TryGetProp(JsonElement el, string camel, string pascal, out JsonElement value)
    {
        if (el.TryGetProperty(camel, out value) || el.TryGetProperty(pascal, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    private static string? TryGetString(JsonElement el, string camel, string pascal) =>
        TryGetProp(el, camel, pascal, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string> SelectTools(string lower, string? preferredProvider, bool sfLive, bool pvLive)
    {
        var pref = (preferredProvider ?? string.Empty).Trim().ToLowerInvariant();
        var wantSf = pref.Contains("salesforce") || WantsSalesforce(lower);
        var wantPv = pref.Contains("planview") || WantsPlanview(lower);

        if (wantSf && !wantPv && sfLive)
        {
            return [PickSalesforceTool(lower)];
        }

        if (wantPv && !wantSf && pvLive)
        {
            return [PickPlanviewTool(lower)];
        }

        var tools = new List<string>();
        if (sfLive && (wantSf || !wantPv))
        {
            tools.Add(PickSalesforceTool(lower));
        }

        if (pvLive && (wantPv || !wantSf))
        {
            tools.Add(PickPlanviewTool(lower));
        }

        if (tools.Count == 0 && sfLive)
        {
            tools.Add("salesforce_snapshot");
        }

        if (tools.Count == 0 && pvLive)
        {
            tools.Add("planview_tenant_snapshot");
        }

        return tools;
    }

    private static string PickSalesforceTool(string lower)
    {
        if (lower.Contains("health") || lower.Contains("sf health") || lower.Contains("run sf"))
        {
            return "salesforce_health";
        }

        if (lower.Contains("contact") || lower.Contains("opportunit") || lower.Contains("pipeline")
            || lower.Contains("lead") || lower.Contains("account") || lower.Contains("user")
            || lower.Contains("show my") || lower.Contains("list ") || lower.Contains("fetch")
            || lower.Contains("how many"))
        {
            return "salesforce_fetch";
        }

        return "salesforce_snapshot";
    }

    private static string PickPlanviewTool(string lower)
    {
        // Snapshot when the ask includes purchased/usage/licenses; plain health otherwise
        if (lower.Contains("bought") || lower.Contains("purchased") || lower.Contains("usage")
            || lower.Contains("entitlement") || lower.Contains("license") || lower.Contains("seat"))
        {
            return "planview_tenant_snapshot";
        }

        if (lower.Contains("health") && !lower.Contains("sf ") && !lower.Contains("salesforce"))
        {
            return "planview_tenant_health";
        }

        return "planview_tenant_snapshot";
    }

    private static Dictionary<string, string?> BuildArgs(string tool, string lower, string question)
    {
        if (tool != "salesforce_fetch")
        {
            return new Dictionary<string, string?>();
        }

        var resource =
            lower.Contains("contact") ? "contacts"
            : lower.Contains("opportunit") || lower.Contains("pipeline") ? "opportunities"
            : lower.Contains("lead") ? "leads"
            : lower.Contains("user") ? "users"
            : "accounts";

        return new Dictionary<string, string?>
        {
            ["resource"] = resource,
            ["limit"] = "10",
            ["question"] = question
        };
    }

    private static bool WantsSalesforce(string lower) =>
        lower.Contains("salesforce") || lower.Contains("crm") || lower.Contains("account")
        || lower.Contains("opportunity") || lower.Contains("lead") || lower.Contains("contact")
        || lower.Contains("pipeline") || lower.Contains("sf health") || lower.Contains("show my")
        || lower.Contains("list accounts") || lower.Contains("list opportunities");

    private static bool WantsPlanview(string lower) =>
        lower.Contains("planview") || lower.Contains("adaptivework") || lower.Contains("purchased")
        || lower.Contains("usage") || lower.Contains("entitlement") || lower.Contains("seat")
        || lower.Contains("ppm") || lower.Contains("bought") || lower.Contains("license");

    private static bool IsLive(CustomerTenantConnection? conn, bool allowDemo) =>
        conn is { AuthMode: ConnectionAuthMode.AdminConsentOAuth }
        || (allowDemo && conn is { AuthMode: ConnectionAuthMode.Demo });

    private async Task<TenantMcpToolResult> SfHealthAsync(string key, CancellationToken ct)
    {
        var report = await salesforce.HealthCheckAsync(key, ct);
        return new TenantMcpToolResult
        {
            ToolName = "salesforce_health",
            Provider = "Salesforce",
            CustomerKey = key,
            Ok = report.Healthy,
            Summary = report.Healthy
                ? $"OK · {report.UserName ?? report.UserEmail} · {report.OrganizationName ?? report.OrganizationId} · {report.LatencyMs}ms"
                : $"{report.Status}: {report.Error}",
            Error = report.Healthy ? null : report.Error,
            PayloadJson = JsonSerializer.Serialize(report, JsonOpts)
        };
    }

    private async Task<TenantMcpToolResult> SfFetchAsync(string key, string resource, int limit, CancellationToken ct)
    {
        var fetch = await salesforce.FetchAsync(key, resource, limit, ct);
        return new TenantMcpToolResult
        {
            ToolName = "salesforce_fetch",
            Provider = "Salesforce",
            CustomerKey = key,
            Ok = fetch.Ok,
            Summary = fetch.Summary,
            Error = fetch.Ok ? null : fetch.Error,
            PayloadJson = JsonSerializer.Serialize(fetch, JsonOpts)
        };
    }

    private async Task<TenantMcpToolResult> SfSnapshotAsync(string key, CancellationToken ct)
    {
        var snap = await salesforce.GetSnapshotAsync(key, ct);
        return new TenantMcpToolResult
        {
            ToolName = "salesforce_snapshot",
            Provider = "Salesforce",
            CustomerKey = key,
            Ok = snap.Health.Healthy || snap.Accounts.Count > 0,
            Summary = snap.Summary,
            PayloadJson = JsonSerializer.Serialize(snap, JsonOpts)
        };
    }

    private async Task<TenantMcpToolResult> SfLookupAsync(string? email, string? company, string key, CancellationToken ct)
    {
        var ctx = await salesforce.LookupAsync(email, company, key, ct);
        return new TenantMcpToolResult
        {
            ToolName = "salesforce_lookup_customer",
            Provider = "Salesforce",
            CustomerKey = key,
            Ok = ctx.Found,
            Summary = ctx.Summary,
            PayloadJson = JsonSerializer.Serialize(ctx, JsonOpts)
        };
    }

    private async Task<TenantMcpToolResult> PvHealthAsync(string key, CancellationToken ct)
    {
        var report = await planview.HealthCheckAsync(key, ct);
        return new TenantMcpToolResult
        {
            ToolName = "planview_tenant_health",
            Provider = "Planview",
            CustomerKey = key,
            Ok = report.Healthy,
            Summary = $"{report.Status} · {report.LatencyMs}ms · {report.Source}",
            PayloadJson = JsonSerializer.Serialize(report, JsonOpts)
        };
    }

    private async Task<TenantMcpToolResult> PvSnapshotAsync(string key, CancellationToken ct)
    {
        var snap = await planview.GetSnapshotAsync(key, ct);
        return new TenantMcpToolResult
        {
            ToolName = "planview_tenant_snapshot",
            Provider = "Planview",
            CustomerKey = key,
            Ok = snap.Found || snap.Health.Healthy,
            Summary = snap.Summary,
            PayloadJson = JsonSerializer.Serialize(snap, JsonOpts)
        };
    }

    private async Task<TenantMcpToolResult> ListConnectionsAsync(string? provider, CancellationToken ct)
    {
        TenantProvider? filter = null;
        if (!string.IsNullOrWhiteSpace(provider) && Enum.TryParse<TenantProvider>(provider, true, out var parsed))
        {
            filter = parsed;
        }

        var list = await connections.ListAsync(filter, ct);
        var publicViews = list.Select(c => new
        {
            c.ConnectionId,
            Provider = c.Provider.ToString(),
            AuthMode = c.AuthMode.ToString(),
            c.CustomerKey,
            c.CustomerName,
            c.AdminConsentGranted,
            c.Status,
            c.ConnectedAt,
            HasRefreshToken = !string.IsNullOrWhiteSpace(c.RefreshToken)
        }).ToList();

        return new TenantMcpToolResult
        {
            ToolName = "tenant_list_connections",
            Ok = true,
            Summary = $"{publicViews.Count} connection(s)",
            PayloadJson = JsonSerializer.Serialize(publicViews, JsonOpts)
        };
    }

    private static object? TryParseJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(json);
        }
        catch
        {
            return json;
        }
    }
}
