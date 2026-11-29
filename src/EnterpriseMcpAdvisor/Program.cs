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
builder.Services.AddSingleton<McpServerService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

// ================= EMBEDDED MCP SERVER (JSON-RPC 2.0) =================
app.MapGet("/mcp", (McpServerService mcp) => Results.Ok(new
{
    status = "ready",
    protocol = "Model Context Protocol (JSON-RPC 2.0 over HTTP)",
    endpoint = "POST /mcp",
    supportedMethods = new[] { "initialize", "tools/list", "tools/call", "resources/list", "resources/read" },
    connectors = new[] { "planview", "salesforce", "outsystems" },
    toolCount = mcp.Tools.Count,
    resourceCount = mcp.Resources.Count
}));

app.MapPost("/mcp", async (McpJsonRpcRequest rpcRequest, McpServerService mcp, CancellationToken ct) =>
{
    var response = await mcp.HandleRequestAsync(rpcRequest, ct);
    return Results.Ok(response);
});

// ================= REST ADVISORY & KB APIS =================
app.MapGet("/api/health", (KnowledgeBaseService kb, AdvisoryEngineService advisor, McpServerService mcp) => Results.Ok(new
{
    status = "healthy",
    runtime = ".NET 8 Blazor + Embedded MCP Server",
    azureFoundryLiveMode = advisor.IsLiveAzureFoundryConfigured,
    planviewProductsIndexed = kb.PlanviewKb.Products.Count,
    offeringTiers = kb.PlanviewKb.OfferingTiers.Count,
    mcpTools = mcp.Tools.Count,
    latestIngestionRunId = kb.LatestIngestionRun.RunId
}));

app.MapPost("/api/advise", async (CustomerAdvisoryRequest req, AdvisoryEngineService advisor, CancellationToken ct) =>
{
    var result = await advisor.AdviseAsync(req, ct);
    return Results.Ok(result);
});

app.MapGet("/api/kb/search", (string? q, string? connector, int? topK, KnowledgeBaseService kb) =>
    Results.Ok(kb.Search(q ?? string.Empty, connector, topK ?? 6)));

app.MapPost("/api/kb/ingest", async (KnowledgeBaseService kb, CancellationToken ct) =>
    Results.Ok(await kb.RunIngestionPipelineAsync(ct)));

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
