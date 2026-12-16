using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/surveys")]
public sealed class SurveysController(ISurveyStore surveys) : ControllerBase
{
    [HttpGet("new-customer")]
    public async Task<SurveyDefinition> Get(CancellationToken ct) => await surveys.GetAsync(ct);

    [HttpPut("new-customer")]
    public async Task<ActionResult<SurveyView>> Put([FromBody] SurveyDefinition body, CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized(new { message = "Sign in to change the survey questions." });
        }

        body.Id = CustomerSurvey.Id;
        body.Audience = CustomerSurvey.Id;
        body.Title = string.IsNullOrWhiteSpace(body.Title) ? "New customer" : body.Title.Trim();
        body.Intro = string.IsNullOrWhiteSpace(body.Intro)
            ? "A few answers help me recommend the right fit."
            : body.Intro.Trim();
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
        return CustomerSurvey.ToView(body, new SurveyResponseRecord(), editing: true);
    }
}
