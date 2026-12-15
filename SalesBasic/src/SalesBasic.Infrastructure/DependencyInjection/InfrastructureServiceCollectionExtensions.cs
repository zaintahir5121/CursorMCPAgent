using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Catalogue;
using SalesBasic.Infrastructure.Crm;
using SalesBasic.Infrastructure.Governance;
using SalesBasic.Infrastructure.Handoff;
using SalesBasic.Infrastructure.Knowledge;
using SalesBasic.Infrastructure.Persistence;
using SalesBasic.Infrastructure.Sdr;

namespace SalesBasic.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddSalesBasicInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SalesBasicOptions>(configuration.GetSection(SalesBasicOptions.SectionName));
        services.AddHttpClient(nameof(TeamsSalesNotifier));

        services.AddSingleton<ISessionStore, FileSessionStore>();
        services.AddSingleton<IKnowledgeSearch, FileKnowledgeSearch>();
        services.AddSingleton<ICatalogueService, FileCatalogueService>();
        services.AddSingleton<IContentSafetyGate, BasicContentSafetyGate>();
        services.AddSingleton<IPriceGuard, CataloguePriceGuard>();
        services.AddSingleton<ICostMonitor, TokenCostMonitor>();
        services.AddSingleton<ICrmConnector, FileSalesforceConnector>();
        services.AddSingleton<ISalesNotifier, TeamsSalesNotifier>();
        services.AddSingleton<IAnalyticsSink, FileAnalyticsSink>();
        services.AddSingleton<IIcpQualifier, FileIcpQualifier>();
        services.AddSingleton<IAccountGuideService, FileAccountGuideService>();
        services.AddSingleton<ITargetAccountDirectory, FileTargetAccountDirectory>();
        services.AddSingleton<IMeetingScheduler, InMemoryMeetingScheduler>();
        return services;
    }
}
