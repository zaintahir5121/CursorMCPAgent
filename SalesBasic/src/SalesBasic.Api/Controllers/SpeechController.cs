using Microsoft.AspNetCore.Mvc;
using SalesBasic.Core.Abstractions;

namespace SalesBasic.Api.Controllers;

[ApiController]
[Route("api/speech")]
public sealed class SpeechController(ISpeechService speech) : ControllerBase
{
    [HttpGet("status")]
    public Task<SpeechStatus> Status(CancellationToken ct) => speech.GetStatusAsync(ct);

    [HttpPost("speak")]
    public async Task<IActionResult> Speak([FromBody] SpeakBody body, CancellationToken ct)
    {
        var audio = await speech.SpeakAsync(body.Text ?? string.Empty, ct);
        if (audio is null)
        {
            var status = await speech.GetStatusAsync(ct);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = status.Missing ?? "Neural speech is not ready." });
        }

        return File(audio.Bytes, audio.ContentType);
    }

    [HttpPost("listen")]
    [RequestSizeLimit(8_000_000)]
    public async Task<IActionResult> Listen(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length < 64)
        {
            return BadRequest(new { error = "Audio is required." });
        }

        await using var stream = file.OpenReadStream();
        var text = await speech.ListenAsync(stream, file.ContentType, file.FileName, ct);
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
    }
}
