using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/speech")]
public sealed class SpeechController(ISpeechService speech) : ControllerBase
{
    [HttpGet("status")]
    public Task<SpeechStatus> Status(CancellationToken ct) => speech.GetStatusAsync(ct);

    [HttpGet("listen-ticket")]
    public async Task<IActionResult> ListenTicket(CancellationToken ct)
    {
        var ticket = await speech.IssueListenTicketAsync(ct);
        return ticket is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Live listen is not ready." })
            : Ok(ticket);
    }

    [HttpGet("avatar-ticket")]
    public async Task<IActionResult> AvatarTicket(CancellationToken ct)
    {
        var ticket = await speech.IssueAvatarTicketAsync(ct);
        return ticket is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "The Azure Speech avatar is not ready." })
            : Ok(ticket);
    }

    [HttpPost("speak")]
    public async Task<IActionResult> Speak([FromBody] SpeakBody body, CancellationToken ct)
    {
        var audio = await speech.SpeakAsync(body.Text ?? string.Empty, ct, body.Language);
        if (audio is null)
        {
            var status = await speech.GetStatusAsync(ct);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = status.Missing ?? "Neural speech is not ready." });
        }

        return File(audio.Bytes, audio.ContentType);
    }

    [HttpPost("listen")]
    [RequestSizeLimit(8_000_000)]
    public async Task<IActionResult> Listen(IFormFile? file, [FromQuery] string? language, CancellationToken ct)
    {
        if (file is null || file.Length < 64)
        {
            return BadRequest(new { error = "Audio is required." });
        }

        await using var stream = file.OpenReadStream();
        var text = await speech.ListenAsync(stream, file.ContentType, file.FileName, ct, language);
        if (string.IsNullOrWhiteSpace(text))
        {
            var status = await speech.GetStatusAsync(ct);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = status.Missing ?? "Neural listen is not ready." });
        }

        return Ok(new { text });
    }

    public sealed class SpeakBody
    {
        public string? Text { get; set; }
        public string? Language { get; set; }
    }
}
