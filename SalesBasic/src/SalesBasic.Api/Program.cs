using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Api.Mcp;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.DependencyInjection;

using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "SalesBasic API",
        Version = "v1",
        Description = "Inbound Salesforce + Planview sales advisor (REST + MCP)."
    });
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin());
});

builder.Services.AddSalesBasicInfrastructure(builder.Configuration);
builder.Services.AddSalesBasicAgents();

builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithTools<SalesBasicMcpTools>();

var app = builder.Build();

var options = app.Configuration.GetSection(SalesBasicOptions.SectionName).Get<SalesBasicOptions>() ?? new SalesBasicOptions();
Directory.CreateDirectory(Path.GetFullPath(options.SessionStorePath));
Directory.CreateDirectory(Path.GetFullPath(options.CrmStorePath));
Directory.CreateDirectory(Path.GetFullPath(options.AnalyticsPath));

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("SalesBasic:EnableSwagger", true))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapMcp("/mcp");

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "healthy",
    product = options.ProductName,
    layers = new[]
    {
        "channels-edge-identity",
        "orchestration-ai",
        "mcp-server",
        "knowledge-handoff"
    }
}));

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
