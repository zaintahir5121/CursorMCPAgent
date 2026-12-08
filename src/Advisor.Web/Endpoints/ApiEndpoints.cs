using System.Text;
using System.Text.Json;
using Advisor.Core.Abstractions;
using Advisor.Core.Models;
using Advisor.Core.Options;
using Advisor.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Advisor.Web.Endpoints;

public static class ApiEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static IEndpointRouteBuilder MapAgoneApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/health", (IKnowledgeStore store, IOptions<AdvisorOptions> opt, IGroundedComposer composer, ISearchIndexSync search, Advisor.Core.Agentic.IAgentRuntime agents) =>
            Results.Ok(new
            {
                app = opt.Value.AppName,
                status = "healthy",
                utc = DateTimeOffset.UtcNow,
                architecture = new
                {
                    generation = composer.IsEnabled ? "foundry-openai" : "deterministic",
                    retrieval = search.IsConfigured ? "azure-ai-search+local-fallback" : "local-hybrid",
                    mcp = "/mcp",
                    agentic = opt.Value.Agentic.Enabled,
                    channels = new[] { "customer", "internal" }
                },
                knowledge = store.GetStats(),
                agentTools = agents.ListTools("internal")
            }));

        api.MapPost("/advise", async (ChatRequest request, IAdvisorService advisor, CancellationToken ct) =>
        {
            var result = await advisor.AdviseAsync(request, ct);
            return Results.Json(result, JsonOptions);
        });

        api.MapGet("/products", (string? domain, IKnowledgeStore store) =>
        {
            ProductDomain? d = ParseDomain(domain);
            return Results.Json(store.GetProducts(d), JsonOptions);
        });

        api.MapGet("/rag/search", async (string q, string? domain, int? topK, IRagRetriever rag, IOptions<AdvisorOptions> opt, CancellationToken ct) =>
        {
            var hits = await rag.RetrieveAsync(q, ParseDomain(domain), topK ?? opt.Value.Rag.TopK, ct);
            return Results.Json(hits.Select(h => new
            {
                h.Score,
                h.Chunk.ChunkId,
                h.Chunk.ProductId,
                h.Chunk.Title,
                h.Chunk.Text,
                product = h.Product?.Name
            }), JsonOptions);
        });

        api.MapGet("/kb/stats", (IKnowledgeStore store) => Results.Json(store.GetStats(), JsonOptions));

        // ---- Admin KB update surface (header: X-AGONE-Admin-Key) ----
        var admin = api.MapGroup("/admin/kb").AddEndpointFilter(AdminKeyFilter);

        admin.MapPost("/sync-search", async (ISearchIndexSync search, CancellationToken ct) =>
        {
            var count = await search.SyncAsync(ct);
            return Results.Ok(new { syncedChunks = count, configured = search.IsConfigured });
        });

        admin.MapPost("/reload", async (IKnowledgeStore store, CancellationToken ct) =>
        {
            await store.ReloadAsync(ct);
            return Results.Ok(store.GetStats());
        });

        admin.MapPost("/products", async (ProductRecord product, IKnowledgeStore store, CancellationToken ct) =>
        {
            await store.UpsertProductAsync(product, ct);
            return Results.Ok(product);
        });

        admin.MapDelete("/products/{id}", async (string id, IKnowledgeStore store, CancellationToken ct) =>
        {
            await store.DeleteProductAsync(id, ct);
            return Results.Ok(new { deleted = id });
        });

        admin.MapPost("/import", async (HttpRequest request, IKnowledgeStore store, CancellationToken ct) =>
        {
            var replace = string.Equals(request.Query["replace"], "true", StringComparison.OrdinalIgnoreCase);
            using var reader = new StreamReader(request.Body, Encoding.UTF8);
            var json = await reader.ReadToEndAsync(ct);
            var catalog = JsonSerializer.Deserialize<KnowledgeCatalogDocument>(json, JsonOptions)
                          ?? throw new InvalidOperationException("Invalid catalog JSON");
            await store.ImportCatalogAsync(catalog, replace, ct);
            return Results.Ok(store.GetStats());
        });

        admin.MapPost("/documents/{domain}", async (string domain, HttpRequest request, IKnowledgeStore store, CancellationToken ct) =>
        {
            if (!Enum.TryParse<ProductDomain>(domain, true, out var d))
                return Results.BadRequest("domain must be planview or salesforce");

            var form = await request.ReadFormAsync(ct);
            var file = form.Files.FirstOrDefault();
            if (file is null) return Results.BadRequest("file required");
            await using var stream = file.OpenReadStream();
            using var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync(ct);
            await store.ImportRawDocumentsAsync(d, file.FileName, content, ct);
            return Results.Ok(store.GetStats());
        });

        return app;
    }

    private static ProductDomain? ParseDomain(string? domain)
        => domain?.ToLowerInvariant() switch
        {
            "planview" => ProductDomain.Planview,
            "salesforce" => ProductDomain.Salesforce,
            _ => null
        };

    private static async ValueTask<object?> AdminKeyFilter(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var opt = ctx.HttpContext.RequestServices.GetRequiredService<IOptions<AdvisorOptions>>().Value;
        if (!ctx.HttpContext.Request.Headers.TryGetValue("X-AGONE-Admin-Key", out var key) ||
            key != opt.AdminApiKey)
        {
            return Results.Unauthorized();
        }
        return await next(ctx);
    }
}
