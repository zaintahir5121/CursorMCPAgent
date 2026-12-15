using Microsoft.Extensions.DependencyInjection;
using SalesBasic.Agents.Coordinator;
using SalesBasic.Agents.Discovery;
using SalesBasic.Agents.Knowledge;
using SalesBasic.Agents.Licensing;
using SalesBasic.Agents.Recommendation;
using SalesBasic.Core.Abstractions;

namespace SalesBasic.Agents.DependencyInjection;

public static class AgentServiceCollectionExtensions
{
    public static IServiceCollection AddSalesBasicAgents(this IServiceCollection services)
    {
        services.AddSingleton<IAgent, DiscoveryAgent>();
        services.AddSingleton<IAgent, KnowledgeAgent>();
        services.AddSingleton<IAgent, RecommendationAgent>();
        services.AddSingleton<IAgent, LicensingAgent>();
        services.AddSingleton<ICoordinator, SalesCoordinator>();
        return services;
    }
}
