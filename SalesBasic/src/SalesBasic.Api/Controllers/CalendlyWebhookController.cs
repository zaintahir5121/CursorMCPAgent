using Microsoft.AspNetCore.Mvc;
using SalesBasic.Infrastructure.Calendar;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/calendly")]
public sealed class CalendlyWebhookController(CalendlyWebhookHandler handler) : ControllerBase
{
    [HttpPost("webhook")]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        var signature = Request.Headers["Calendly-Webhook-Signature"].ToString();
        if (!handler.Authorize(signature, body, DateTimeOffset.UtcNow))
        {
            return Unauthorized(new { error = "Calendly signature was not accepted." });
        }

        var applied = await handler.ApplyAsync(body, ct);
        return Ok(new { accepted = true, booked = applied });
    }
}
