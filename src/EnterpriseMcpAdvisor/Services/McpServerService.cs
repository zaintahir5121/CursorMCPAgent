using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using EnterpriseMcpAdvisor.Models;

namespace EnterpriseMcpAdvisor.Services;

public sealed class McpServerService
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly KnowledgeBaseService _kb;
    private readonly AdvisoryEngineService _advisor;
    private readonly ConnectorOrchestratorService _connectors;
    private readonly PlanviewChatService _chat;
    private readonly DeliveryWorkflowService _workflow;
    private readonly PartnerLicenseAuditService _partnerAudit;
    private readonly IConfiguration _config;
    private readonly List<McpTraceEntry> _traces = new();
    private readonly object _lock = new();

    public IReadOnlyList<McpToolDescriptor> Tools { get; }
    public IReadOnlyList<McpResourceDescriptor> Resources { get; }

    public McpServerService(
        KnowledgeBaseService kb,
        AdvisoryEngineService advisor,
        ConnectorOrchestratorService connectors,
        PlanviewChatService chat,
        DeliveryWorkflowService workflow,
        PartnerLicenseAuditService partnerAudit,
        IConfiguration config)
    {
        _kb = kb;
        _advisor = advisor;
        _connectors = connectors;
        _chat = chat;
        _workflow = workflow;
        _partnerAudit = partnerAudit;
        _config = config;

        Tools = BuildToolCatalog();
        Resources = BuildResourceCatalog();
    }

    public IReadOnlyList<McpTraceEntry> GetTraces(int max = 15)
    {
        lock (_lock)
        {
            return _traces.Take(max).ToList();
        }
    }

    public async Task<McpJsonRpcResponse> HandleRequestAsync(McpJsonRpcRequest request, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var method = request.Method ?? string.Empty;
        var toolOrResource = method;
        var connector = "mcp-core";
        McpJsonRpcResponse response;

        try
        {
            switch (method)
            {
                case "initialize":
                    response = Ok(request.Id, new
                    {
                        protocolVersion = _config["McpServer:ProtocolVersion"] ?? "2025-03-26",
                        capabilities = new
                        {
                            tools = new { listChanged = false },
                            resources = new { subscribe = false, listChanged = false }
                        },
                        serverInfo = new
                        {
                            name = _config["McpServer:Name"] ?? "enterprise-mcp-agentic-advisor",
                            version = _config["McpServer:Version"] ?? "1.0.0",
                            connectors = new[] { "planview", "salesforce", "outsystems" }
                        }
                    });
                    break;

                case "tools/list":
                    response = Ok(request.Id, new
                    {
                        tools = Tools.Select(t => new
                        {
                            name = t.Name,
                            description = $"[{t.Connector.ToUpperInvariant()} | {t.Mode}] {t.Description}",
                            inputSchema = t.InputSchema
                        })
                    });
                    break;

                case "tools/call":
                    var toolName = GetString(request.Params, "name");
                    toolOrResource = toolName;
                    connector = Tools.FirstOrDefault(t => t.Name == toolName)?.Connector ?? "unknown";
                    var args = ExtractArguments(request.Params);
                    var callPayload = await DispatchToolAsync(toolName, args, ct);
                    response = Ok(request.Id, new
                    {
                        content = new object[]
                        {
                            new
                            {
                                type = "text",
                                text = $"{toolName} executed cleanly across {connector} connector (see structuredContent)."
                            }
                        },
                        structuredContent = callPayload,
                        isError = false
                    });
                    break;

                case "resources/list":
                    response = Ok(request.Id, new { resources = Resources });
                    break;

                case "resources/read":
                    var uri = GetString(request.Params, "uri");
                    toolOrResource = uri;
                    var text = ReadResource(uri);
                    response = Ok(request.Id, new
                    {
                        contents = new object[]
                        {
                            new
                            {
                                uri,
                                mimeType = "application/json",
                                text
                            }
                        }
                    });
                    break;

                default:
                    response = Error(request.Id, -32601, $"Unsupported MCP method '{method}'. Supported methods: initialize, tools/list, tools/call, resources/list, resources/read.");
                    break;
            }
        }
        catch (Exception ex)
        {
            response = Error(request.Id, -32603, ex.Message);
        }

        sw.Stop();
        RecordTrace(new McpTraceEntry
        {
            Method = method,
            ToolOrResource = toolOrResource,
            Connector = connector,
            DurationMs = (int)Math.Max(1, sw.ElapsedMilliseconds),
            Success = response.Error is null,
            RequestJson = JsonSerializer.Serialize(request, PrettyJson),
            ResponseJson = JsonSerializer.Serialize(response, PrettyJson)
        });

        return response;
    }

    private async Task<object> DispatchToolAsync(string toolName, Dictionary<string, JsonElement> args, CancellationToken ct)
    {
        return toolName switch
        {
            "planview_ask_kb" => await _chat.AskAsync(
                GetArgString(args, "question", "What Planview products fit CTO/CEO visibility and global resources?"), ct),
            "workflow_build_solution" => await _workflow.BuildSolutionAsync(new WorkflowBuildRequest
            {
                Prompt = GetArgString(args, "prompt", "Enterprise Planview portfolio & resource planning solution"),
                ClientAgent = GetArgString(args, "clientAgent", "GitHub Copilot Agent"),
                TargetType = GetArgString(args, "targetType", "Azure VM Showcase")
            }, ct),
            "workflow_validate_solution" => _workflow.ValidateRun(
                GetArgString(args, "runId", _workflow.ListRuns(1).FirstOrDefault()?.RunId ?? "")),
            "workflow_submit_approval" => _workflow.SubmitForApproval(
                GetArgString(args, "runId", _workflow.ListRuns(1).FirstOrDefault()?.RunId ?? ""),
                GetArgString(args, "requestedBy", "GitHub Copilot Agent")),
            "workflow_approve_and_publish" => _workflow.ApproveAndPublish(
                GetArgString(args, "runId", _workflow.ListRuns(1).FirstOrDefault()?.RunId ?? ""),
                new WorkflowApprovalRequest
                {
                    ApproverName = GetArgString(args, "approverName", "CTIO / Lead Architect"),
                    TargetType = GetArgString(args, "targetType", "Azure VM Showcase"),
                    Note = GetArgString(args, "note", "Approved via Central MCP gate.")
                }),
            "planview_search_kb" => new
            {
                query = GetArgString(args, "query", "Planview Portfolios licensing"),
                hits = _kb.Search(GetArgString(args, "query", "Planview Portfolios licensing"), "planview", GetArgInt(args, "topK", 5))
            },
            "planview_recommend_solution" => await _advisor.AdviseAsync(new CustomerAdvisoryRequest
            {
                ConnectorTarget = "planview",
                CustomerName = GetArgString(args, "customerName", "Global Enterprise Corp"),
                CustomerType = GetArgString(args, "customerType", "New Customer"),
                UserCount = GetArgInt(args, "userCount", 125),
                NeedsExecutiveVisibility = GetArgBool(args, "needsExecutiveVisibility", true),
                NeedsGlobalResourcePlanning = GetArgBool(args, "needsGlobalResourcePlanning", true),
                NeedsProjectFinancialsAndRedos = GetArgBool(args, "needsProjectFinancialsAndRedos", true),
                NeedsToolIntegrations = GetArgBool(args, "needsToolIntegrations", true),
                NeedsAiAndAgenticAutomation = GetArgBool(args, "needsAiAndAgenticAutomation", true),
                NeedsNvMspProvisioning = GetArgBool(args, "needsNvMspProvisioning", true),
                RequirementsText = GetArgString(args, "requirements", "Need CTO/CEO portfolio dashboards, global resource visibility, project financials and budgets.")
            }, ct),
            "planview_provision_msp_user" => _connectors.ProvisionNvMspPlanviewUser(
                GetArgString(args, "customerName", "Global Enterprise Corp"),
                GetArgString(args, "userEmail", "cto.sponsor@enterprise.com"),
                GetArgString(args, "role", "Portfolio Management FLEX User"),
                GetArgString(args, "tier", "Tier 3 — Enterprise")),
            "planview_get_portfolio_snapshot" => _connectors.GetPlanviewPortfolioSnapshot(
                GetArgString(args, "customerName", "Global Enterprise Corp")),
            "salesforce_advise_architecture" => await _advisor.AdviseAsync(new CustomerAdvisoryRequest
            {
                ConnectorTarget = "salesforce",
                CustomerName = GetArgString(args, "customerName", "Apex Commercial Group"),
                UserCount = GetArgInt(args, "userCount", 150),
                RequirementsText = GetArgString(args, "requirements", "Automate opportunity triage, quote approvals, and Agentforce CRM workflows.")
            }, ct),
            "salesforce_automate_opportunity_flow" => _connectors.ExecuteSalesforceOpportunityFlow(
                GetArgString(args, "accountName", "Apex Commercial Group"),
                GetArgString(args, "opportunityName", "Enterprise Planview + Salesforce Transformation"),
                GetArgDecimal(args, "estimatedValue", 420000m)),
            "salesforce_sync_deal_to_planview" => _connectors.SyncSalesforceDealToPlanview(
                GetArgString(args, "accountName", "Apex Commercial Group"),
                GetArgString(args, "dealName", "Global PMO Modernization FY27"),
                GetArgDecimal(args, "budget", 420000m)),
            "outsystems_advise_ai_sdlc" => await _advisor.AdviseAsync(new CustomerAdvisoryRequest
            {
                ConnectorTarget = "outsystems",
                CustomerName = GetArgString(args, "customerName", "FinTech Digital Factory"),
                UserCount = GetArgInt(args, "userCount", 90),
                RequirementsText = GetArgString(args, "requirements", "Implement AI SDLC on OutSystems ODC with Mentor, Context Graph, and Agent Guardrails.")
            }, ct),
            "outsystems_generate_sdlc_blueprint" => _connectors.GenerateOutSystemsAiSdlcBlueprint(
                GetArgString(args, "appName", "CustomerAdvisoryPortal"),
                GetArgString(args, "requirements", "Multi-tenant customer onboarding portal with license approvals and executive dashboard.")),
            "outsystems_run_guardrail_audit" => _connectors.RunOutSystemsGuardrailAudit(
                GetArgString(args, "appName", "CustomerAdvisoryPortal")),
            "partner_list_customers" => _partnerAudit.ListTenants(),
            "partner_run_license_health_check" => _partnerAudit.RunHealthCheck(
                GetArgString(args, "tenantId", "my-fin-01"),
                GetArgBool(args, "includeAnviMcp", true)),
            _ => throw new InvalidOperationException($"Unknown MCP tool '{toolName}'.")
        };
    }

    private string ReadResource(string uri) => uri switch
    {
        "kb://planview/catalog" => JsonSerializer.Serialize(_kb.PlanviewKb, PrettyJson),
        "kb://connectors/all" => JsonSerializer.Serialize(_kb.ConnectorsKb, PrettyJson),
        "schema://azure-ai-search/index" => _kb.SearchIndexSchemaJson,
        _ => throw new InvalidOperationException($"Unknown MCP resource URI '{uri}'.")
    };

    private static McpJsonRpcResponse Ok(object? id, object result) => new() { Id = id, Result = result };
    private static McpJsonRpcResponse Error(object? id, int code, string message) => new()
    {
        Id = id,
        Error = new McpJsonRpcError { Code = code, Message = message }
    };

    private void RecordTrace(McpTraceEntry trace)
    {
        lock (_lock)
        {
            _traces.Insert(0, trace);
            if (_traces.Count > 25)
                _traces.RemoveAt(_traces.Count - 1);
        }
    }

    private static string GetString(Dictionary<string, object?>? dict, string key)
    {
        if (dict is null || !dict.TryGetValue(key, out var val) || val is null) return string.Empty;
        return val is JsonElement je ? (je.GetString() ?? string.Empty) : val.ToString() ?? string.Empty;
    }

    private static Dictionary<string, JsonElement> ExtractArguments(Dictionary<string, object?>? dict)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (dict is null || !dict.TryGetValue("arguments", out var raw) || raw is null) return result;
        if (raw is JsonElement je && je.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in je.EnumerateObject())
                result[prop.Name] = prop.Value.Clone();
        }
        else
        {
            var serialized = JsonSerializer.Serialize(raw);
            using var doc = JsonDocument.Parse(serialized);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                    result[prop.Name] = prop.Value.Clone();
            }
        }
        return result;
    }

    private static string GetArgString(Dictionary<string, JsonElement> args, string key, string fallback)
    {
        if (!args.TryGetValue(key, out var el)) return fallback;
        return el.ValueKind == JsonValueKind.String ? (el.GetString() ?? fallback) : el.ToString();
    }

    private static int GetArgInt(Dictionary<string, JsonElement> args, string key, int fallback)
    {
        if (!args.TryGetValue(key, out var el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v)) return v;
        return int.TryParse(el.ToString(), out var p) ? p : fallback;
    }

    private static decimal GetArgDecimal(Dictionary<string, JsonElement> args, string key, decimal fallback)
    {
        if (!args.TryGetValue(key, out var el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var v)) return v;
        return decimal.TryParse(el.ToString(), out var p) ? p : fallback;
    }

    private static bool GetArgBool(Dictionary<string, JsonElement> args, string key, bool fallback)
    {
        if (!args.TryGetValue(key, out var el)) return fallback;
        if (el.ValueKind is JsonValueKind.True or JsonValueKind.False) return el.GetBoolean();
        return bool.TryParse(el.ToString(), out var b) ? b : fallback;
    }

    private static List<McpToolDescriptor> BuildToolCatalog() => new()
    {
        new()
        {
            Name = "planview_ask_kb",
            Connector = "planview",
            Mode = "AMA Chatbot",
            Description = "Answers any natural-language Planview question directly from the Planview Public Knowledge Base with verified citations.",
            InputSchema = new { type = "object", properties = new { question = new { type = "string" } }, required = new[] { "question" } },
            SampleArguments = new() { ["question"] = "Which Planview products fit CTO/CEO visibility, budgets, and global resources?" }
        },
        new()
        {
            Name = "workflow_build_solution",
            Connector = "mcp-governance",
            Mode = "Govern & Build",
            Description = "Builds a governed Planview solution blueprint & deployment artifacts from the Public KB for a Client Agent.",
            InputSchema = new { type = "object", properties = new { prompt = new { type = "string" }, clientAgent = new { type = "string" }, targetType = new { type = "string" } }, required = new[] { "prompt" } },
            SampleArguments = new() { ["prompt"] = "Enterprise Planview Tier 3 solution with NV MSP", ["clientAgent"] = "GitHub Copilot Agent", ["targetType"] = "Azure VM Showcase" }
        },
        new()
        {
            Name = "workflow_validate_solution",
            Connector = "mcp-governance",
            Mode = "Validate",
            Description = "Executes automated KB citation, Tier licensing, PII redaction, and schema validation gates on a built solution.",
            InputSchema = new { type = "object", properties = new { runId = new { type = "string" } }, required = new[] { "runId" } },
            SampleArguments = new() { ["runId"] = "WF-LATEST" }
        },
        new()
        {
            Name = "workflow_submit_approval",
            Connector = "mcp-governance",
            Mode = "Approval Gate",
            Description = "Submits a validated solution artifact to the Human-in-the-Loop Approval Gate prior to VM or Agent publishing.",
            InputSchema = new { type = "object", properties = new { runId = new { type = "string" }, requestedBy = new { type = "string" } }, required = new[] { "runId" } },
            SampleArguments = new() { ["runId"] = "WF-LATEST", ["requestedBy"] = "GitHub Copilot Agent" }
        },
        new()
        {
            Name = "workflow_approve_and_publish",
            Connector = "mcp-governance",
            Mode = "Publish to VM/Agent",
            Description = "Approves a pending artifact and publishes it to the target Azure VM Showcase or Live MCP Agent endpoint.",
            InputSchema = new { type = "object", properties = new { runId = new { type = "string" }, approverName = new { type = "string" }, targetType = new { type = "string" }, note = new { type = "string" } }, required = new[] { "runId" } },
            SampleArguments = new() { ["runId"] = "WF-LATEST", ["approverName"] = "Solution Architect", ["targetType"] = "Azure VM Showcase", ["note"] = "Approved for live showcase." }
        },
        new()
        {
            Name = "planview_search_kb",
            Connector = "planview",
            Mode = "Advisory",
            Description = "Hybrid semantic + keyword search over Planview public product listings, FLEX/role licensing, Hub, Viz & Anvi AAUs.",
            InputSchema = new { type = "object", properties = new { query = new { type = "string" }, topK = new { type = "integer" } }, required = new[] { "query" } },
            SampleArguments = new() { ["query"] = "CTO CEO portfolio dashboard project financials global resource FLEX", ["topK"] = 4 }
        },
        new()
        {
            Name = "planview_recommend_solution",
            Connector = "planview",
            Mode = "Advisory",
            Description = "Analyzes new/existing customer requirements and recommends Planview product mix, Tier 1/2/3, discovery pricing & NV Fit Scorecard.",
            InputSchema = new { type = "object", properties = new { customerName = new { type = "string" }, customerType = new { type = "string" }, userCount = new { type = "integer" }, requirements = new { type = "string" } }, required = new[] { "requirements" } },
            SampleArguments = new() { ["customerName"] = "Northstar Energy Group", ["customerType"] = "New Customer", ["userCount"] = 180, ["requirements"] = "Need CTO/CEO portfolio visibility, global resource capacity, CapEx budgets/redos, Jira sync and AI insights." }
        },
        new()
        {
            Name = "planview_provision_msp_user",
            Connector = "planview",
            Mode = "Agentic API",
            Description = "Executes NV MSP automated user creation in Planview via Admin SCIM/REST API with FLEX/Admin role & Planview.Me dashboard.",
            InputSchema = new { type = "object", properties = new { customerName = new { type = "string" }, userEmail = new { type = "string" }, role = new { type = "string" }, tier = new { type = "string" } }, required = new[] { "customerName", "userEmail" } },
            SampleArguments = new() { ["customerName"] = "Northstar Energy Group", ["userEmail"] = "elena.cto@northstarenergy.com", ["role"] = "Portfolio Management FLEX User", ["tier"] = "Tier 3 — Enterprise" }
        },
        new()
        {
            Name = "planview_get_portfolio_snapshot",
            Connector = "planview",
            Mode = "Agentic API",
            Description = "Retrieves live executive portfolio metrics: Planned-vs-Actual budgets (redos), global resource utilization & Anvi AI risks.",
            InputSchema = new { type = "object", properties = new { customerName = new { type = "string" } }, required = new[] { "customerName" } },
            SampleArguments = new() { ["customerName"] = "Northstar Energy Group" }
        },
        new()
        {
            Name = "salesforce_advise_architecture",
            Connector = "salesforce",
            Mode = "Advisory",
            Description = "Advises on Salesforce Cloud editions, Agentforce licensing, Hosted MCP Servers, and CRM workflow automation.",
            InputSchema = new { type = "object", properties = new { customerName = new { type = "string" }, userCount = new { type = "integer" }, requirements = new { type = "string" } }, required = new[] { "requirements" } },
            SampleArguments = new() { ["customerName"] = "Apex Commercial Group", ["userCount"] = 140, ["requirements"] = "Automate lead qualification, opportunity quotes, and Agentforce service workflows." }
        },
        new()
        {
            Name = "salesforce_automate_opportunity_flow",
            Connector = "salesforce",
            Mode = "Agentic API",
            Description = "Executes a Salesforce Hosted MCP Flow action to enrich an Opportunity, prepare quotes, and route approvals.",
            InputSchema = new { type = "object", properties = new { accountName = new { type = "string" }, opportunityName = new { type = "string" }, estimatedValue = new { type = "number" } }, required = new[] { "accountName" } },
            SampleArguments = new() { ["accountName"] = "Apex Commercial Group", ["opportunityName"] = "Global PMO & CRM Modernization", ["estimatedValue"] = 485000 }
        },
        new()
        {
            Name = "salesforce_sync_deal_to_planview",
            Connector = "salesforce",
            Mode = "Agentic API",
            Description = "Cross-connector automation: Converts a Closed-Won Salesforce Deal into a Planview Project with budget & resource demand.",
            InputSchema = new { type = "object", properties = new { accountName = new { type = "string" }, dealName = new { type = "string" }, budget = new { type = "number" } }, required = new[] { "accountName" } },
            SampleArguments = new() { ["accountName"] = "Apex Commercial Group", ["dealName"] = "FY27 Global Delivery Program", ["budget"] = 485000 }
        },
        new()
        {
            Name = "outsystems_advise_ai_sdlc",
            Connector = "outsystems",
            Mode = "Advisory",
            Description = "Evaluates OutSystems ODC/O11 AI SDLC maturity, Mentor adoption, Agent Workbench, and Enterprise Context Graph.",
            InputSchema = new { type = "object", properties = new { customerName = new { type = "string" }, userCount = new { type = "integer" }, requirements = new { type = "string" } }, required = new[] { "requirements" } },
            SampleArguments = new() { ["customerName"] = "Velocity Digital Bank", ["userCount"] = 95, ["requirements"] = "Build governed AI SDLC factory on OutSystems ODC with Mentor and automated compliance checks." }
        },
        new()
        {
            Name = "outsystems_generate_sdlc_blueprint",
            Connector = "outsystems",
            Mode = "Agentic API",
            Description = "Generates an OutSystems ODC AI SDLC blueprint (Entities, Reactive Screens, Server Actions, Data Fabric & BDD Tests).",
            InputSchema = new { type = "object", properties = new { appName = new { type = "string" }, requirements = new { type = "string" } }, required = new[] { "appName" } },
            SampleArguments = new() { ["appName"] = "EnterpriseLicenseAdvisorApp", ["requirements"] = "Self-service customer portal for Planview/Salesforce discovery, approvals, and NV MSP onboarding." }
        },
        new()
        {
            Name = "outsystems_run_guardrail_audit",
            Connector = "outsystems",
            Mode = "Agentic API",
            Description = "Executes Enterprise Context Graph dependency, PII redaction, and OutSystems Agent Guardrails pre-release compliance audit.",
            InputSchema = new { type = "object", properties = new { appName = new { type = "string" } }, required = new[] { "appName" } },
            SampleArguments = new() { ["appName"] = "EnterpriseLicenseAdvisorApp" }
        },
        new()
        {
            Name = "partner_list_customers",
            Connector = "planview",
            Mode = "Partner Audit",
            Description = "Lists demo Malaysian Planview partner customer tenants available for OAuth 2.0 + PKCE license health checks.",
            InputSchema = new { type = "object", properties = new { } },
            SampleArguments = new()
        },
        new()
        {
            Name = "partner_run_license_health_check",
            Connector = "planview",
            Mode = "Partner Audit",
            Description = "Runs the 4-step Partner Audit Agent (OAuth 2.0 + PKCE -> Admin REST APIs + optional Anvi MCP + Partner CRM/Billing -> Bought vs. Used Optimization Report).",
            InputSchema = new { type = "object", properties = new { tenantId = new { type = "string" }, includeAnviMcp = new { type = "boolean" } }, required = new[] { "tenantId" } },
            SampleArguments = new() { ["tenantId"] = "my-fin-01", ["includeAnviMcp"] = true }
        }
    };

    private static List<McpResourceDescriptor> BuildResourceCatalog() => new()
    {
        new() { Uri = "kb://planview/catalog", Name = "Planview Public Knowledge Base", Description = "Verified Planview products, Tier 1/2/3 matrix, pricing discovery & NV MSP rules." },
        new() { Uri = "kb://connectors/all", Name = "Enterprise 3-Connector Catalog", Description = "Unified Planview, Salesforce, and OutSystems connector profiles." },
        new() { Uri = "schema://azure-ai-search/index", Name = "Azure AI Search (Foundry IQ) Index Schema", Description = "Production hybrid HNSW vector + semantic index definition JSON." }
    };
}
