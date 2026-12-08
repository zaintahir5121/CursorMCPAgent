using Advisor.Core.Abstractions;
using Advisor.Core.Options;
using Advisor.Knowledge;
using Advisor.Web.Endpoints;
using Advisor.Web.Mcp;
using ModelContextProtocol.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseIISIntegration();

builder.Services.AddAgoneAdvisorServices(builder.Configuration);
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin()));

builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithTools<AgoneAdvisorMcpTools>();

var app = builder.Build();

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapAgoneApi();
app.MapMcp("/mcp");

// Load KB at startup
using (var scope = app.Services.CreateScope())
{
    var store = scope.ServiceProvider.GetRequiredService<IKnowledgeStore>();
    await store.ReloadAsync();
}

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
