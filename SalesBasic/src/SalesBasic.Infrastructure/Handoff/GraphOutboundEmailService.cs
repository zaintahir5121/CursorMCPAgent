using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Handoff;

/// <summary>
/// Sends real-time email via Microsoft Graph Mail.Send when configured;
/// otherwise archives the message under AnalyticsPath so the flow never breaks.
/// </summary>
public sealed class GraphOutboundEmailService(
    IHttpClientFactory httpClientFactory,
    IOptions<SalesBasicOptions> options,
    ILogger<GraphOutboundEmailService> logger) : IOutboundEmailService
{
    private string? _token;
    private DateTimeOffset _expires = DateTimeOffset.MinValue;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<EmailSendResult> SendAsync(OutboundEmailMessage message, CancellationToken ct = default)
    {
        var archiveDir = Path.Combine(Path.GetFullPath(options.Value.AnalyticsPath), "outbound-email");
        Directory.CreateDirectory(archiveDir);
        var archivePath = Path.Combine(archiveDir, $"{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(archivePath, JsonSerializer.Serialize(message, new JsonSerializerOptions { WriteIndented = true }), ct);
        if (!string.IsNullOrWhiteSpace(message.BodyHtml))
        {
            await File.WriteAllTextAsync(Path.ChangeExtension(archivePath, ".html"), message.BodyHtml, ct);
        }

        var o = options.Value;
        var from = string.IsNullOrWhiteSpace(o.SalesOutboundFromEmail) ? o.GraphMailboxUser : o.SalesOutboundFromEmail;
        if (!o.HasGraphCalendar || string.IsNullOrWhiteSpace(from))
        {
            return new EmailSendResult
            {
                Sent = false,
                Mode = "archived",
                Summary =
                    $"Email archived locally (Graph Mail.Send not configured). Set GraphTenantId/ClientId/Secret + SalesOutboundFromEmail (or GraphMailboxUser) in appsettings.json. Archive: `{archivePath}`",
                Error = "Graph outbound email not configured"
            };
        }

        try
        {
            await EnsureTokenAsync(ct);
            var client = httpClientFactory.CreateClient(nameof(GraphOutboundEmailService));
            var payload = new
            {
                message = new
                {
                    subject = message.Subject,
                    body = new
                    {
                        contentType = string.IsNullOrWhiteSpace(message.BodyHtml) ? "Text" : "HTML",
                        content = string.IsNullOrWhiteSpace(message.BodyHtml) ? message.BodyText : message.BodyHtml
                    },
                    toRecipients = new[] { new { emailAddress = new { address = message.To } } },
                    ccRecipients = string.IsNullOrWhiteSpace(message.Cc)
                        ? Array.Empty<object>()
                        : new object[] { new { emailAddress = new { address = message.Cc } } }
                },
                saveToSentItems = true
            };

            using var req = new HttpRequestMessage(HttpMethod.Post,
                $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(from)}/sendMail")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            using var res = await client.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                logger.LogWarning("Graph sendMail failed {Status} {Body}", res.StatusCode, body);
                return new EmailSendResult
                {
                    Sent = false,
                    Mode = "archived",
                    Summary = $"Graph sendMail failed ({(int)res.StatusCode}). Message archived at `{archivePath}`.",
                    Error = Trim(body)
                };
            }

            return new EmailSendResult
            {
                Sent = true,
                Mode = "graph",
                Summary = $"Email sent via Microsoft Graph to **{message.To}**" +
                          (string.IsNullOrWhiteSpace(message.Cc) ? "" : $" (cc {message.Cc})")
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Outbound email failed");
            return new EmailSendResult
            {
                Sent = false,
                Mode = "archived",
                Summary = $"Email send error — archived at `{archivePath}`. {ex.Message}",
                Error = ex.Message
            };
        }
    }

    private async Task EnsureTokenAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_token) && DateTimeOffset.UtcNow < _expires) return;
        await _gate.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(_token) && DateTimeOffset.UtcNow < _expires) return;
            var o = options.Value;
            var client = httpClientFactory.CreateClient(nameof(GraphOutboundEmailService));
            var url = $"https://login.microsoftonline.com/{o.GraphTenantId}/oauth2/v2.0/token";
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = o.GraphClientId,
                ["client_secret"] = o.GraphClientSecret,
                ["scope"] = "https://graph.microsoft.com/.default",
                ["grant_type"] = "client_credentials"
            });
            using var res = await client.PostAsync(url, content, ct);
            res.EnsureSuccessStatusCode();
            var token = await JsonSerializer.DeserializeAsync<TokenResponse>(await res.Content.ReadAsStreamAsync(ct),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, ct)
                        ?? throw new InvalidOperationException("Empty Graph token");
            _token = token.AccessToken;
            _expires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, token.ExpiresIn - 120));
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Trim(string body) => body.Length <= 300 ? body : body[..300] + "…";

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = string.Empty;
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; } = 3600;
    }
}
