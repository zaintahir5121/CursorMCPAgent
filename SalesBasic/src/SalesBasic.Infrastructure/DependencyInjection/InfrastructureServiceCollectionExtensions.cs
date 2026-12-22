using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Ai;
using SalesBasic.Infrastructure.Calendar;
using SalesBasic.Infrastructure.Catalogue;
using SalesBasic.Infrastructure.Connections;
using SalesBasic.Infrastructure.Crm;
using SalesBasic.Infrastructure.Governance;
using SalesBasic.Infrastructure.Handoff;
using SalesBasic.Infrastructure.Knowledge;
using SalesBasic.Infrastructure.Mcp;
using SalesBasic.Infrastructure.Data;
using SalesBasic.Infrastructure.Persistence;
using SalesBasic.Infrastructure.Planview;
using SalesBasic.Infrastructure.Sdr;

namespace SalesBasic.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddSalesBasicInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SalesBasicOptions>(configuration.GetSection(SalesBasicOptions.SectionName));
        var snapshot = configuration.GetSection(SalesBasicOptions.SectionName).Get<SalesBasicOptions>() ?? new SalesBasicOptions();
        SalesSqlProbe.EnsureDatabase(snapshot.SqlConnectionString);
        var sqlReady = SalesSqlProbe.TryOpen(snapshot.SqlConnectionString);
        services.PostConfigure<SalesBasicOptions>(o =>
        {
            o.UseSqlServer = sqlReady;
            o.SqlServerStatus = string.IsNullOrWhiteSpace(snapshot.SqlConnectionString)
                ? "not-configured"
                : sqlReady ? "ready" : "unreachable";
        });
        if (sqlReady)
        {
            services.AddDbContext<SalesDbContext>(o => o.UseSqlServer(snapshot.SqlConnectionString));
            services.AddSingleton<ISessionStore, SqlSessionStore>();
            services.AddSingleton<ICustomerConnectionStore, SqlCustomerConnectionStore>();
            services.AddSingleton<IBuyerMemoryStore, SqlBuyerMemoryStore>();
        }
        else
        {
            services.AddSingleton<ISessionStore, FileSessionStore>();
            services.AddSingleton<ICustomerConnectionStore, FileCustomerConnectionStore>();
            services.AddSingleton<IBuyerMemoryStore, FileBuyerMemoryStore>();
        }

        services.AddSingleton<ISalesSignIn, SalesSignInService>();
        services.AddHttpClient(nameof(TeamsSalesNotifier));
        services.AddHttpClient(nameof(GraphOutboundEmailService));
        services.AddHttpClient(nameof(AzureOpenAiClient));
        services.AddHttpClient(nameof(AzureFoundrySpeechService), client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient(nameof(SalesforceCustomerLookup));
        services.AddHttpClient(nameof(GraphMeetingScheduler));
        services.AddHttpClient(nameof(CalendlyBookingService), client => client.Timeout = TimeSpan.FromSeconds(8));
        services.AddHttpClient(nameof(TenantOAuthService));
        services.AddHttpClient(nameof(PlanviewTenantClient));

        services.AddSingleton<IIntegrationSettings, IntegrationSettingsService>();
        services.AddSingleton<AzureOpenAiClient>();
        services.AddSingleton<ISpeechService, AzureFoundrySpeechService>();
        services.AddSingleton<HybridKnowledgeSearch>();
        services.AddSingleton<IKnowledgeSearch>(sp => sp.GetRequiredService<HybridKnowledgeSearch>());
        services.AddSingleton<IDocumentIngester, HandbookDocumentIngester>();
        services.AddSingleton<IRagAnswerer, HybridRagAnswerer>();
        services.AddSingleton<IReplyReviewer, LlmReplyReviewer>();
        services.AddSingleton<ICallNoteWriter, LlmCallNoteWriter>();
        services.AddSingleton<ISurveyStore, SurveyStore>();
        services.AddSingleton<TenantOAuthService>();
        services.AddSingleton<ITenantOAuthService>(sp => sp.GetRequiredService<TenantOAuthService>());
        services.AddSingleton<SalesforceCustomerLookup>();
        services.AddSingleton<ISalesforceCustomerLookup>(sp => sp.GetRequiredService<SalesforceCustomerLookup>());
        services.AddSingleton<FileSalesforceConnector>();
        services.AddSingleton<ICrmConnector, HybridSalesforceConnector>();
        services.AddSingleton<IMeetingScheduler, GraphMeetingScheduler>();
        services.AddSingleton<ICalendlyBooking, CalendlyBookingService>();
        services.AddSingleton<CalendlyWebhookHandler>();
        services.AddSingleton<IPlanviewTenantClient, PlanviewTenantClient>();
        services.AddSingleton<ITenantMcpBridge, TenantMcpBridgeService>();

        services.AddSingleton<ICatalogueService, FileCatalogueService>();
        services.AddSingleton<IContentSafetyGate, BasicContentSafetyGate>();
        services.AddSingleton<IPriceGuard, CataloguePriceGuard>();
        services.AddSingleton<ICostMonitor, TokenCostMonitor>();
        services.AddSingleton<ISalesNotifier, TeamsSalesNotifier>();
        services.AddSingleton<IOutboundEmailService, GraphOutboundEmailService>();
        services.AddSingleton<IAnalyticsSink, FileAnalyticsSink>();
        services.AddSingleton<IIcpQualifier, FileIcpQualifier>();
        services.AddSingleton<IAccountGuideService, FileAccountGuideService>();
        services.AddSingleton<ITargetAccountDirectory, FileTargetAccountDirectory>();
        return services;
    }
}
