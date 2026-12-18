using Microsoft.Extensions.DependencyInjection;
using SalesBasic.Agents.Coordinator;
using SalesBasic.Agents.Discovery;
using SalesBasic.Agents.Knowledge;
using SalesBasic.Agents.Licensing;
using SalesBasic.Agents.Meeting;
using SalesBasic.Agents.Nurture;
using SalesBasic.Agents.Pitch;
using SalesBasic.Agents.Recommendation;
using SalesBasic.Agents.Tenant;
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
        services.AddSingleton<IAgent, MeetingAgent>();
        services.AddSingleton<IAgent, NurtureAgent>();
        services.AddSingleton<IAgent, PitchAgent>();
        services.AddSingleton<IAgent, TenantInsightsAgent>();
        services.AddSingleton<ICoordinator, SalesCoordinator>();
        return services;
    }
}
