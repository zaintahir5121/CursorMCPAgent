using EnterpriseMcpAdvisor.Components;
using EnterpriseMcpAdvisor.Models;
using EnterpriseMcpAdvisor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddHttpClient();
builder.Services.AddSingleton<KnowledgeBaseService>();
builder.Services.AddSingleton<ConnectorOrchestratorService>();
builder.Services.AddSingleton<AdvisoryEngineService>();
builder.Services.AddSingleton<PlanviewChatService>();
builder.Services.AddSingleton<DeliveryWorkflowService>();
builder.Services.AddSingleton<PartnerLicenseAuditService>();
builder.Services.AddSingleton<McpServerService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

// ================= CENTRAL MCP SERVER (JSON-RPC 2.0) =================
app.MapGet("/mcp", (McpServerService mcp) => Results.Ok(new
{
    status = "ready",
    protocol = "Model Context Protocol (JSON-RPC 2.0 over HTTP)",
    endpoint = "POST /mcp",
    flow = "Client Agent (Copilot / Custom / AMA Chatbot) -> Central MCP -> Public KB -> Govern & Build -> Validate -> Approval -> Publish to VM/Agent",
    supportedMethods = new[] { "initialize", "tools/list", "tools/call", "resources/list", "resources/read" },
    connectors = new[] { "planview", "salesforce", "outsystems", "mcp-governance" },
    toolCount = mcp.Tools.Count,
    resourceCount = mcp.Resources.Count
}));

app.MapPost("/mcp", async (McpJsonRpcRequest rpcRequest, McpServerService mcp, CancellationToken ct) =>
{
    var response = await mcp.HandleRequestAsync(rpcRequest, ct);
    return Results.Ok(response);
});

// ================= AMA CHATBOT & GOVERNED WORKFLOW APIS =================
app.MapGet("/api/health", (KnowledgeBaseService kb, PlanviewChatService chat, McpServerService mcp, DeliveryWorkflowService wf) => Results.Ok(new
{
    status = "healthy",
    runtime = ".NET 8 Blazor 1-Page Planview AMA Chatbot + Central MCP Server",
    azureFoundryLiveMode = chat.IsLiveAzureFoundryConfigured,
    planviewProductsIndexed = kb.PlanviewKb.Products.Count,
    offeringTiers = kb.PlanviewKb.OfferingTiers.Count,
    mcpTools = mcp.Tools.Count,
    workflowRuns = wf.ListRuns(25).Count
}));

app.MapPost("/api/chat", async (ChatAskRequest req, PlanviewChatService chat, CancellationToken ct) =>
{
    var answer = await chat.AskAsync(req.Question, ct);
    return Results.Ok(answer);
});

app.MapGet("/api/workflow", (DeliveryWorkflowService wf) => Results.Ok(wf.ListRuns(20)));

app.MapPost("/api/workflow/build", async (WorkflowBuildRequest req, DeliveryWorkflowService wf, CancellationToken ct) =>
    Results.Ok(await wf.BuildSolutionAsync(req, ct)));

app.MapPost("/api/workflow/{runId}/validate", (string runId, DeliveryWorkflowService wf) =>
    Results.Ok(wf.ValidateRun(runId)));

app.MapPost("/api/workflow/{runId}/submit-approval", (string runId, DeliveryWorkflowService wf) =>
    Results.Ok(wf.SubmitForApproval(runId)));

app.MapPost("/api/workflow/{runId}/approve-publish", (string runId, WorkflowApprovalRequest req, DeliveryWorkflowService wf) =>
    Results.Ok(wf.ApproveAndPublish(runId, req)));

app.MapPost("/api/advise", async (CustomerAdvisoryRequest req, AdvisoryEngineService advisor, CancellationToken ct) =>
    Results.Ok(await advisor.AdviseAsync(req, ct)));

app.MapGet("/api/kb/search", (string? q, string? connector, int? topK, KnowledgeBaseService kb) =>
    Results.Ok(kb.Search(q ?? string.Empty, connector, topK ?? 6)));

app.MapPost("/api/kb/ingest", async (KnowledgeBaseService kb, CancellationToken ct) =>
    Results.Ok(await kb.RunIngestionPipelineAsync(ct)));

// ================= PARTNER PLANVIEW TENANT HEALTH CHECK (OAUTH 2.0 + PKCE DEMO) =================
app.MapGet("/api/partner/tenants", (PartnerLicenseAuditService audit) =>
    Results.Ok(audit.ListTenants()));

app.MapPost("/api/partner/oauth/initiate", (PartnerOAuthInitiateRequest req, PartnerLicenseAuditService audit) =>
    Results.Ok(audit.InitiateOAuthPkce(req.TenantId, req.IncludeAnviMcp)));

app.MapPost("/api/partner/oauth/approve", (PartnerOAuthApproveRequest req, PartnerLicenseAuditService audit) =>
    Results.Ok(audit.ApproveOAuthAndIssueToken(req.SessionId, req.IncludeAnviMcp)));

app.MapPost("/api/partner/health-check", (PartnerHealthCheckRequest req, PartnerLicenseAuditService audit) =>
    Results.Ok(audit.RunHealthCheck(req.TenantId, req.IncludeAnviMcp, req.AccessTokenPreview)));

// ================= DELIVERABLE DOWNLOADS (DOCX / PPTX / DRAW.IO) =================
app.MapGet("/api/downloads/{kind}/{fileName}", (string kind, string fileName, IWebHostEnvironment env) =>
{
    var safeFile = Path.GetFileName(fileName);
    var subFolder = kind.ToLowerInvariant() switch
    {
        "docs" => "docs",
        "diagrams" => "diagrams",
        "kb" => "knowledge-base",
        _ => string.Empty
    };
    if (string.IsNullOrEmpty(subFolder)) return Results.NotFound();

    var candidatePaths = new[]
    {
        Path.Combine(env.ContentRootPath, "artifacts", subFolder, safeFile),
        Path.Combine(env.ContentRootPath, subFolder, safeFile),
        Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", subFolder, safeFile)),
        Path.Combine(AppContext.BaseDirectory, "artifacts", subFolder, safeFile),
        Path.Combine(AppContext.BaseDirectory, subFolder, safeFile)
    };

    var found = candidatePaths.FirstOrDefault(File.Exists);
    if (found is null) return Results.NotFound();

    var contentType = Path.GetExtension(found).ToLowerInvariant() switch
    {
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".drawio" => "application/xml",
        ".json" => "application/json",
        _ => "application/octet-stream"
    };

    return Results.File(found, contentType, safeFile);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
