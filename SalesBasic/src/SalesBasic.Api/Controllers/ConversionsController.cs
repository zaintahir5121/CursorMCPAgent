using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/conversions")]
public sealed class ConversionsController(IAnalyticsSink analytics) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized(new { error = "Sign in to read conversions." });
        }

        return Ok(await analytics.ListConversionsAsync(80, ct));
    }
}
