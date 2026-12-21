using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/surveys")]
public sealed class SurveysController(ISurveyStore surveys) : ControllerBase
{
    [HttpGet("{id}")]
    public async Task<ActionResult<SurveyDefinition>> Get(string id, CancellationToken ct)
    {
        if (!CustomerSurvey.Known(id))
        {
            return NotFound();
        }

        return await surveys.GetAsync(id, ct);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<SurveyView>> Put(string id, [FromBody] SurveyDefinition body, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized(new { message = "Sign in to change the survey questions." });
        }

        if (!CustomerSurvey.Known(id))
        {
            return NotFound();
        }

        body.Id = id.Trim().ToLowerInvariant();
        var fallback = CustomerSurvey.Default(body.Id);
        body.Title = string.IsNullOrWhiteSpace(body.Title) ? fallback.Title : body.Title.Trim();
        body.Intro = string.IsNullOrWhiteSpace(body.Intro) ? fallback.Intro : body.Intro.Trim();
        body.Questions = (body.Questions ?? [])
            .Where(q => !string.IsNullOrWhiteSpace(q.Prompt))
            .Select(q =>
            {
                q.Prompt = q.Prompt.Trim();
                q.Id = string.IsNullOrWhiteSpace(q.Id) ? "q" + Guid.NewGuid().ToString("N")[..8] : q.Id.Trim();
                q.Options = (q.Options ?? []).Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
                return q;
            })
            .Take(12)
            .ToList();
        if (body.Questions.Count == 0)
        {
            return BadRequest(new { message = "Keep at least one question." });
        }

        await surveys.SaveDefinitionAsync(body, ct);
        return CustomerSurvey.ToStep(body, new Dictionary<string, string>(), 0, editing: true);
    }
}
