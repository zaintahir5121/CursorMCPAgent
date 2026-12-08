using Advisor.Core.Models;

namespace Advisor.Core.Services;

public interface IAdvisorService
{
    Task<AdvisorResponse> AdviseAsync(ChatRequest request, CancellationToken ct = default);
}
