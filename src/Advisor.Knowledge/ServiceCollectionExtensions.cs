using Advisor.Core.Abstractions;
using Advisor.Core.Options;
using Advisor.Core.Services;
using Advisor.Knowledge.Indexing;
using Advisor.Knowledge.Rag;
using Advisor.Knowledge.Store;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Advisor.Knowledge;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAgoneAdvisorServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AdvisorOptions>(configuration.GetSection(AdvisorOptions.SectionName));
        services.AddSingleton<KnowledgeChunker>();
        services.AddSingleton<IEmbeddingService, AzureOpenAiEmbeddingService>();
        services.AddSingleton<IKnowledgeStore, FileKnowledgeStore>();
        services.AddSingleton<IRagRetriever, HybridRagRetriever>();
        services.AddSingleton<IAdvisorService, AdvisorService>();
        return services;
    }
}
