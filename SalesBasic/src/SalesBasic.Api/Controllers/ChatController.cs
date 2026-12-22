using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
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
    IReplyStream replyStream,
    IOptions<SalesBasicOptions> options) : ControllerBase
{
    private static readonly JsonSerializerOptions StreamJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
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

    [HttpPost("message/stream")]
    public async Task MessageStream([FromBody] ChatRequest request, CancellationToken ct = default)
    {
        request.CanEditSurvey = User.Identity?.IsAuthenticated == true;
        HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Append("X-Accel-Buffering", "no");
        await Response.StartAsync(ct);

        if (replyStream is SalesBasic.Api.Streaming.ReplyStream live)
        {
            live.Attach(async (eventName, payload, token) =>
            {
                var json = JsonSerializer.Serialize(payload, StreamJson);
                await Response.WriteAsync($"event: {eventName}\ndata: {json}\n\n", token);
                await Response.Body.FlushAsync(token);
            });
        }

        using var scope = ReplyStreamAmbient.Use(replyStream);
        try
        {
            await replyStream.WriteAsync("status", new { text = "Checking the knowledge notes…" }, ct);
            var response = await coordinator.HandleAsync(request, ct);
            await replyStream.WriteAsync("done", response, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            await replyStream.WriteAsync("error", new { text = "Something went wrong sending that message." }, CancellationToken.None);
        }
    }

    [HttpPost("{sessionId}/handoff")]
    public Task<HandoffPacket> Handoff(string sessionId, CancellationToken ct = default) =>
        coordinator.HandoffAsync(sessionId, ct);

    [HttpPost("{sessionId}/rfp")]
    [RequestSizeLimit(40_000_000)]
    public async Task<ActionResult<ChatResponse>> UploadRfp(string sessionId, IFormFile file, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "Choose a requirement file to upload." });
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".pdf" or ".docx" or ".txt" or ".md" or ".markdown" or ".csv"))
        {
            return BadRequest(new { message = "Supported types: pdf, docx, txt, md, csv." });
        }

        await using var stream = file.OpenReadStream();
        return Ok(await coordinator.AttachRfpAsync(sessionId, stream, file.FileName, ct));
    }

    [HttpPost("{sessionId}/call-note")]
    public async Task<ActionResult<ChatResponse>> CallNote(string sessionId, CancellationToken ct = default)
    {
        try
        {
            return Ok(await coordinator.FinishCallAsync(sessionId, ct));
        }
        catch (InvalidOperationException)
        {
            return NotFound(new { message = "That chat was not found." });
        }
    }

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
