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
using SalesBasic.Infrastructure.Persistence;
using SalesBasic.Infrastructure.Planview;
using SalesBasic.Infrastructure.Sdr;

namespace SalesBasic.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddSalesBasicInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SalesBasicOptions>(configuration.GetSection(SalesBasicOptions.SectionName));
        services.AddHttpClient(nameof(TeamsSalesNotifier));
        services.AddHttpClient(nameof(GraphOutboundEmailService));
        services.AddHttpClient(nameof(AzureOpenAiClient));
        services.AddHttpClient(nameof(SalesforceCustomerLookup));
        services.AddHttpClient(nameof(GraphMeetingScheduler));
        services.AddHttpClient(nameof(TenantOAuthService));
        services.AddHttpClient(nameof(PlanviewTenantClient));

        services.AddSingleton<IIntegrationSettings, IntegrationSettingsService>();
        services.AddSingleton<AzureOpenAiClient>();
        services.AddSingleton<HybridKnowledgeSearch>();
        services.AddSingleton<IKnowledgeSearch>(sp => sp.GetRequiredService<HybridKnowledgeSearch>());
        services.AddSingleton<IDocumentIngester, HandbookDocumentIngester>();
        services.AddSingleton<IRagAnswerer, HybridRagAnswerer>();
        services.AddSingleton<ICustomerConnectionStore, FileCustomerConnectionStore>();
        services.AddSingleton<TenantOAuthService>();
        services.AddSingleton<ITenantOAuthService>(sp => sp.GetRequiredService<TenantOAuthService>());
        services.AddSingleton<SalesforceCustomerLookup>();
        services.AddSingleton<ISalesforceCustomerLookup>(sp => sp.GetRequiredService<SalesforceCustomerLookup>());
        services.AddSingleton<FileSalesforceConnector>();
        services.AddSingleton<ICrmConnector, HybridSalesforceConnector>();
        services.AddSingleton<IMeetingScheduler, GraphMeetingScheduler>();
        services.AddSingleton<IPlanviewTenantClient, PlanviewTenantClient>();
        services.AddSingleton<ITenantMcpBridge, TenantMcpBridgeService>();

        services.AddSingleton<ISessionStore, FileSessionStore>();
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
