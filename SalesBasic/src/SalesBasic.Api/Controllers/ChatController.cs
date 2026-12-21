using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ChatController(
    ICoordinator coordinator,
    ISessionStore sessions,
    IOptions<SalesBasicOptions> options) : ControllerBase
{
    [HttpPost("start")]
    public Task<ChatResponse> Start(
        [FromQuery] string channel = "web",
        [FromQuery] string? sessionId = null,
        [FromQuery] string? buyerEmail = null,
        [FromQuery] string? language = null,
        CancellationToken ct = default) =>
        coordinator.StartAsync(channel, sessionId, buyerEmail, ct, language);

    [HttpPost("message")]
    public Task<ChatResponse> Message([FromBody] ChatRequest request, CancellationToken ct = default)
    {
        request.CanEditSurvey = User.Identity?.IsAuthenticated == true;
        return coordinator.HandleAsync(request, ct);
    }

    [HttpPost("{sessionId}/handoff")]
    public Task<HandoffPacket> Handoff(string sessionId, CancellationToken ct = default) =>
        coordinator.HandoffAsync(sessionId, ct);

    [HttpGet("sessions")]
    public async Task<ActionResult<IReadOnlyList<ConversationSession>>> Sessions(
        [FromQuery] int take = 30,
        [FromHeader(Name = "X-Admin-Key")] string? adminKey = null,
        CancellationToken ct = default)
    {
        if (!Authorize(adminKey))
        {
            return Unauthorized();
        }

        return Ok(await sessions.ListAsync(take, ct));
    }

    [HttpGet("sessions/{sessionId}")]
    public async Task<ActionResult<ConversationSession>> GetSession(
        string sessionId,
        [FromHeader(Name = "X-Admin-Key")] string? adminKey = null,
        CancellationToken ct = default)
    {
        if (!Authorize(adminKey))
        {
            return Unauthorized();
        }

        var session = await sessions.FindAsync(sessionId, ct);
        return session is null ? NotFound() : session;
    }

    private bool Authorize(string? adminKey)
    {
        var expected = options.Value.AdminApiKey;
        return !string.IsNullOrWhiteSpace(expected) &&
               string.Equals(expected, adminKey, StringComparison.Ordinal);
    }
}
