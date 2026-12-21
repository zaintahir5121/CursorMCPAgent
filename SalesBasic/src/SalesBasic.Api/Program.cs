using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Api.Mcp;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Data;
using SalesBasic.Infrastructure.DependencyInjection;

using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Optional local secrets (gitignored) — never commit API keys
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Flat App Secrets / env vars → SalesBasic:* (Cursor Apps > App Secrets)
MapSecret(builder.Configuration, "AZURE_OPENAI_ENDPOINT", "SalesBasic:AzureOpenAiEndpoint");
MapSecret(builder.Configuration, "AZURE_OPENAI_API_KEY", "SalesBasic:AzureOpenAiApiKey");
MapSecret(builder.Configuration, "AZURE_OPENAI_CHAT_DEPLOYMENT", "SalesBasic:ChatDeployment");
MapSecret(builder.Configuration, "AZURE_OPENAI_EMBEDDING_DEPLOYMENT", "SalesBasic:EmbeddingDeployment");
MapSecret(builder.Configuration, "AZURE_OPENAI_TTS_DEPLOYMENT", "SalesBasic:SpeechTtsDeployment");
MapSecret(builder.Configuration, "AZURE_OPENAI_STT_DEPLOYMENT", "SalesBasic:SpeechSttDeployment");
MapSecret(builder.Configuration, "AZURE_OPENAI_TTS_VOICE", "SalesBasic:SpeechVoice");
MapSecret(builder.Configuration, "AZURE_SPEECH_KEY", "SalesBasic:AzureSpeechKey");
MapSecret(builder.Configuration, "AZURE_SPEECH_REGION", "SalesBasic:AzureSpeechRegion");
MapSecret(builder.Configuration, "AZURE_SPEECH_VOICE", "SalesBasic:AzureSpeechVoice");
MapSecret(builder.Configuration, "AZURE_SEARCH_ENDPOINT", "SalesBasic:AzureSearchEndpoint");
MapSecret(builder.Configuration, "AZURE_SEARCH_API_KEY", "SalesBasic:AzureSearchApiKey");
MapSecret(builder.Configuration, "AZURE_SEARCH_INDEX_NAME", "SalesBasic:AzureSearchIndexName");
MapSecret(builder.Configuration, "SALESFORCE_CLIENT_ID", "SalesBasic:SalesforceClientId");
MapSecret(builder.Configuration, "SALESFORCE_CLIENT_SECRET", "SalesBasic:SalesforceClientSecret");
MapSecret(builder.Configuration, "SALESFORCE_REFRESH_TOKEN", "SalesBasic:SalesforceRefreshToken");
MapSecret(builder.Configuration, "SALESFORCE_LOGIN_URL", "SalesBasic:SalesforceLoginUrl");
MapSecret(builder.Configuration, "SALESFORCE_INSTANCE_URL", "SalesBasic:SalesforceInstanceUrl");
MapSecret(builder.Configuration, "PLANVIEW_CLIENT_ID", "SalesBasic:PlanviewClientId");
MapSecret(builder.Configuration, "PLANVIEW_CLIENT_SECRET", "SalesBasic:PlanviewClientSecret");
MapSecret(builder.Configuration, "PLANVIEW_AUTH_URL", "SalesBasic:PlanviewAuthUrl");
MapSecret(builder.Configuration, "PLANVIEW_TOKEN_URL", "SalesBasic:PlanviewTokenUrl");
MapSecret(builder.Configuration, "PLANVIEW_API_BASE_URL", "SalesBasic:PlanviewApiBaseUrl");
MapSecret(builder.Configuration, "GRAPH_TENANT_ID", "SalesBasic:GraphTenantId");
MapSecret(builder.Configuration, "GRAPH_CLIENT_ID", "SalesBasic:GraphClientId");
MapSecret(builder.Configuration, "GRAPH_CLIENT_SECRET", "SalesBasic:GraphClientSecret");
MapSecret(builder.Configuration, "GRAPH_MAILBOX_USER", "SalesBasic:GraphMailboxUser");
MapSecret(builder.Configuration, "CALENDLY_SCHEDULING_URL", "SalesBasic:CalendlySchedulingUrl");
MapSecret(builder.Configuration, "CALENDLY_API_TOKEN", "SalesBasic:CalendlyApiToken");
MapSecret(builder.Configuration, "CALENDLY_EVENT_TYPE_URI", "SalesBasic:CalendlyEventTypeUri");
MapSecret(builder.Configuration, "CALENDLY_WEBHOOK_SIGNING_KEY", "SalesBasic:CalendlyWebhookSigningKey");
MapSecret(builder.Configuration, "SALESBASIC_PUBLIC_BASE_URL", "SalesBasic:PublicBaseUrl");
MapSecret(builder.Configuration, "TEAMS_WEBHOOK_URL", "SalesBasic:TeamsWebhookUrl");
MapSecret(builder.Configuration, "SALESBASIC_SQL_CONNECTION", "SalesBasic:SqlConnectionString");
MapSecret(builder.Configuration, "ADMIN_API_KEY", "SalesBasic:AdminApiKey");

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddScoped<IReplyStream, SalesBasic.Api.Streaming.ReplyStream>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "SalesBasic API",
        Version = "v1",
        Description = "Inbound Salesforce + Planview sales advisor with Azure AI Search RAG, Graph calendar, and Salesforce sync (REST + MCP)."
    });
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin());
});

builder.Services.AddSalesBasicInfrastructure(builder.Configuration);
builder.Services.AddSalesBasicAgents();

var authOptions = builder.Configuration.GetSection(SalesBasicOptions.SectionName).Get<SalesBasicOptions>() ?? new SalesBasicOptions();
var auth = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "SalesBasic.Auth";
        options.Cookie.HttpOnly = true;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.LoginPath = "/login.html";
    });
if (authOptions.HasEntraSso)
{
    auth.AddOpenIdConnect("Entra", options =>
    {
        options.Authority = $"https://login.microsoftonline.com/{authOptions.GraphTenantId}/v2.0";
        options.ClientId = authOptions.GraphClientId;
        options.ClientSecret = authOptions.GraphClientSecret;
        options.ResponseType = "code";
        options.CallbackPath = "/signin-oidc";
        options.SaveTokens = false;
        options.Scope.Add("email");
        options.TokenValidationParameters.NameClaimType = "preferred_username";
        options.Events = new OpenIdConnectEvents
        {
            OnTokenValidated = async ctx =>
            {
                var email = ctx.Principal?.FindFirstValue("preferred_username")
                            ?? ctx.Principal?.FindFirstValue(ClaimTypes.Email)
                            ?? ctx.Principal?.FindFirstValue("email")
                            ?? "";
                var name = ctx.Principal?.FindFirstValue("name") ?? email;
                var oid = ctx.Principal?.FindFirstValue("oid") ?? ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var signIn = ctx.HttpContext.RequestServices.GetRequiredService<ISalesSignIn>();
                await signIn.RememberEntraUserAsync(email, name, oid, ctx.HttpContext.RequestAborted);
                if (!string.IsNullOrWhiteSpace(email))
                {
                    var identity = (ClaimsIdentity)ctx.Principal!.Identity!;
                    identity.AddClaim(new Claim(ClaimTypes.Name, email));
                    identity.AddClaim(new Claim(ClaimTypes.Role, "Seller"));
                }
            }
        };
    });
}

builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithTools<SalesBasicMcpTools>();

var app = builder.Build();

await SalesDatabaseBootstrap.ApplyAsync(app.Services);

var options = app.Configuration.GetSection(SalesBasicOptions.SectionName).Get<SalesBasicOptions>() ?? new SalesBasicOptions();
Directory.CreateDirectory(Path.GetFullPath(options.SessionStorePath));
Directory.CreateDirectory(Path.GetFullPath(options.CrmStorePath));
Directory.CreateDirectory(Path.GetFullPath(options.AnalyticsPath));
Directory.CreateDirectory(Path.GetFullPath(options.UploadsPath));
Directory.CreateDirectory(Path.GetFullPath(options.LocalVectorPath));
Directory.CreateDirectory(Path.GetFullPath(options.ConnectionsPath));
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.IntegrationSettingsPath))!);

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("SalesBasic:EnableSwagger", true))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
var adminApiKey = app.Configuration["SalesBasic:AdminApiKey"];
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/mcp"))
    {
        if (context.User.Identity?.IsAuthenticated == true || AdminKeyMatches(context, adminApiKey))
        {
            await next();
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    if (IsPublicPath(context.Request.Path) || context.User.Identity?.IsAuthenticated == true)
    {
        await next();
        return;
    }

    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    var back = (context.Request.PathBase + context.Request.Path + context.Request.QueryString).ToString();
    if (string.IsNullOrWhiteSpace(back))
    {
        back = "/";
    }

    context.Response.Redirect("/login.html?returnUrl=" + Uri.EscapeDataString(back));
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapMcp("/mcp");

app.MapGet("/favicon.ico", (IWebHostEnvironment env) =>
{
    var svg = Path.Combine(env.WebRootPath, "favicon.svg");
    return Results.File(svg, "image/svg+xml");
});

app.MapGet("/api/health", (IIntegrationSettings settings) =>
{
    var live = settings.Current;
    return Results.Ok(new
    {
        status = "healthy",
        product = live.ProductName,
        mode = live.AllowDemoIntegrations ? "demo-allowed" : "production",
        integrations = new
        {
            azureOpenAi = live.HasAzureOpenAi,
            azureSpeech = live.HasAzureSpeech,
            azureSearch = live.HasAzureSearch,
            salesforceOAuthApp = live.HasSalesforceOAuthApp,
            salesforceGlobalRefresh = live.HasSalesforce,
            planviewOAuthApp = live.HasPlanviewOAuthApp,
            entraAdminConsent = live.HasEntraAdminConsentApp,
            graphCalendar = live.HasGraphCalendar,
            calendly = live.HasCalendly,
            entraSso = live.HasEntraSso,
            sqlServer = live.SqlServerStatus,
            teams = !string.IsNullOrWhiteSpace(live.TeamsWebhookUrl),
            allowDemoIntegrations = live.AllowDemoIntegrations,
            publicBaseUrl = live.PublicBaseUrl,
            chatDeployment = live.EffectiveChatDeployment,
            embeddingDeployment = live.EmbeddingDeployment
        },
        layers = new[]
        {
            "channels-edge-identity",
            "orchestration-ai-rag-advisory",
            "mcp-server",
            "multi-tenant-oauth-planview-salesforce",
            "knowledge-handoff-crm-calendar"
        }
    });
});

app.MapFallbackToFile("index.html");

app.Run();

static bool IsPublicPath(PathString path)
{
    var value = path.Value ?? "";
    if (value.Equals("/login.html", StringComparison.OrdinalIgnoreCase)
        || value.Equals("/favicon.svg", StringComparison.OrdinalIgnoreCase)
        || value.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }

    if (value.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/api/auth", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/api/health", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/api/calendly", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/signin-oidc", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/signout", StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }

    return value.StartsWith("/api/connections/", StringComparison.OrdinalIgnoreCase)
           && value.Contains("/callback", StringComparison.OrdinalIgnoreCase);
}

static bool AdminKeyMatches(HttpContext context, string? expected) =>
    !string.IsNullOrWhiteSpace(expected) &&
    string.Equals(context.Request.Headers["X-Admin-Key"].ToString(), expected, StringComparison.Ordinal);

static void MapSecret(ConfigurationManager configuration, string envName, string configKey)
{
    var value = Environment.GetEnvironmentVariable(envName);
    if (!string.IsNullOrWhiteSpace(value))
    {
        configuration[configKey] = value;
    }
}

public partial class Program;
