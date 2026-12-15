using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ChatController(ICoordinator coordinator, ISessionStore sessions) : ControllerBase
{
    [HttpPost("start")]
    public Task<ChatResponse> Start([FromQuery] string channel = "web", CancellationToken ct = default) =>
        coordinator.StartAsync(channel, ct);

    [HttpPost("message")]
    public Task<ChatResponse> Message([FromBody] ChatRequest request, CancellationToken ct = default) =>
        coordinator.HandleAsync(request, ct);

    [HttpPost("{sessionId}/handoff")]
    public Task<HandoffPacket> Handoff(string sessionId, CancellationToken ct = default) =>
        coordinator.HandoffAsync(sessionId, ct);

    [HttpGet("sessions")]
    public Task<IReadOnlyList<ConversationSession>> Sessions([FromQuery] int take = 30, CancellationToken ct = default) =>
        sessions.ListAsync(take, ct);

    [HttpGet("sessions/{sessionId}")]
    public async Task<ActionResult<ConversationSession>> GetSession(string sessionId, CancellationToken ct = default)
    {
        var session = await sessions.FindAsync(sessionId, ct);
        return session is null ? NotFound() : session;
    }
}
