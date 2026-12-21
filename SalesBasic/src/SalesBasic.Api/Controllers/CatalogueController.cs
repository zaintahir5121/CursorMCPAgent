using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class CatalogueController(ICatalogueService catalogue, IKnowledgeSearch knowledge) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CatalogueSku>> GetAll(CancellationToken ct = default) =>
        catalogue.GetAllAsync(ct);

    [HttpGet("recommend")]
    public Task<IReadOnlyList<CatalogueSku>> Recommend(
        [FromQuery] string interest = "Both",
        [FromQuery] string? company = null,
        [FromQuery] string? painPoint = null,
        CancellationToken ct = default)
    {
        var prospect = new ProspectProfile
        {
            Company = company,
            PainPoint = painPoint,
            Interest = interest.ToLowerInvariant() switch
            {
                "salesforce" => VendorFocus.Salesforce,
                "planview" => VendorFocus.Planview,
                "both" => VendorFocus.Both,
                _ => VendorFocus.Unknown
            }
        };
        return catalogue.RecommendAsync(prospect, ct);
    }

    [HttpGet("/api/knowledge/search")]
    public Task<IReadOnlyList<KnowledgeHit>> Search(
        [FromQuery] string q,
        [FromQuery] string? vendor = null,
        [FromQuery] int top = 5,
        CancellationToken ct = default) =>
        knowledge.SearchAsync(q, vendor, top, ct);
}
