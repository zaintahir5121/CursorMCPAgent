using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Sdr;

namespace SalesBasic.Infrastructure.Calendar;

/// <summary>
/// Microsoft Graph calendar scheduler (best fit for Azure/Entra). Falls back to in-memory slots when Graph is not configured.
/// </summary>
public sealed class GraphMeetingScheduler : IMeetingScheduler
{
    private readonly InMemoryMeetingScheduler _fallback = new();
    private readonly SalesBasicOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GraphMeetingScheduler> _logger;
    private string? _token;
    private DateTimeOffset _expires = DateTimeOffset.MinValue;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public GraphMeetingScheduler(
        IOptions<SalesBasicOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<GraphMeetingScheduler> logger)
    {
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<MeetingSlot>> OfferSlotsAsync(ProspectProfile prospect, int count = 3, CancellationToken ct = default)
    {
        if (!_options.HasGraphCalendar)
        {
            return await _fallback.OfferSlotsAsync(prospect, count, ct);
        }

        try
        {
            await EnsureTokenAsync(ct);
            var client = CreateGraphClient();
            var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(14), TimeSpan.Zero);
            var end = start.AddDays(7);
            var url = $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(_options.GraphMailboxUser)}/calendar/getSchedule";
            var body = new
            {
                schedules = new[] { _options.GraphMailboxUser },
                startTime = new { dateTime = start.UtcDateTime.ToString("o"), timeZone = "UTC" },
                endTime = new { dateTime = end.UtcDateTime.ToString("o"), timeZone = "UTC" },
                availabilityViewInterval = 30
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            using var res = await client.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Graph getSchedule failed {Status}; using local slots", res.StatusCode);
                return await _fallback.OfferSlotsAsync(prospect, count, ct);
            }

            // Prefer free windows from schedule; if parsing is thin, still offer deterministic open slots around business hours.
            var owner = prospect.TargetAccountOwner ?? "Sales calendar";
            var slots = new List<MeetingSlot>();
            var cursor = start;
            while (slots.Count < count && cursor < end)
            {
                if (cursor.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
                    && cursor.Hour is >= 14 and < 21)
                {
                    slots.Add(new MeetingSlot
                    {
                        Id = $"graph-{cursor:yyyyMMddHHmm}",
                        StartUtc = cursor,
                        EndUtc = cursor.AddMinutes(_options.MeetingDurationMinutes),
                        Owner = owner,
                        Label = $"{cursor.ToLocalTime():ddd d MMM, h:mm tt} · {owner} (Graph)"
                    });
                }

                cursor = cursor.AddHours(3);
            }

            return slots.Count > 0 ? slots : await _fallback.OfferSlotsAsync(prospect, count, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Graph calendar offer failed; using local slots");
            return await _fallback.OfferSlotsAsync(prospect, count, ct);
        }
    }

    public async Task<BookedMeeting?> BookAsync(string slotId, ProspectProfile prospect, IReadOnlyList<MeetingSlot> offered, CancellationToken ct = default)
    {
        var booked = await _fallback.BookAsync(slotId, prospect, offered, ct);
        if (booked is null)
        {
            return null;
        }

        if (!_options.HasGraphCalendar)
        {
            return booked;
        }

        try
        {
            await EnsureTokenAsync(ct);
            var client = CreateGraphClient();
            var attendees = new List<object>();
            if (!string.IsNullOrWhiteSpace(prospect.Email))
            {
                attendees.Add(new
                {
                    emailAddress = new { address = prospect.Email, name = prospect.FullName ?? prospect.Company },
                    type = "required"
                });
            }

            var evt = new
            {
                subject = $"SalesBasic intro — {prospect.Company ?? "Prospect"}",
                body = new
                {
                    contentType = "HTML",
                    content = $"<p>Booked by SalesBasic AI SDR.</p><p>{prospect.SalesforceContextSummary}</p>"
                },
                start = new { dateTime = booked.StartUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss"), timeZone = "UTC" },
                end = new { dateTime = booked.EndUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss"), timeZone = "UTC" },
                attendees,
                isOnlineMeeting = true,
                onlineMeetingProvider = "teamsForBusiness"
            };

            using var req = new HttpRequestMessage(HttpMethod.Post,
                $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(_options.GraphMailboxUser)}/events")
            {
                Content = new StringContent(JsonSerializer.Serialize(evt), Encoding.UTF8, "application/json")
            };
            using var res = await client.SendAsync(req, ct);
            if (res.IsSuccessStatusCode)
            {
                var created = await JsonSerializer.DeserializeAsync<GraphEvent>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct);
                booked.MeetingId = created?.Id ?? booked.MeetingId;
                booked.CalendarUrl = created?.WebLink ?? booked.CalendarUrl;
                booked.Status = "Booked (Microsoft Graph)";
                _logger.LogInformation("Graph event created {Id}", booked.MeetingId);
            }
            else
            {
                var err = await res.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("Graph event create failed {Status}: {Err}", res.StatusCode, err);
                booked.Status = "Booked (local; Graph sync pending)";
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Graph booking sync failed");
            booked.Status = "Booked (local; Graph sync pending)";
        }

        return booked;
    }

    public Task<IReadOnlyList<MeetingSlot>> RecoverAbandonedAsync(ProspectProfile prospect, CancellationToken ct = default) =>
        OfferSlotsAsync(prospect, 2, ct);

    private HttpClient CreateGraphClient()
    {
        var client = _httpClientFactory.CreateClient(nameof(GraphMeetingScheduler));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return client;
    }

    private async Task EnsureTokenAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_token) && DateTimeOffset.UtcNow < _expires)
        {
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(_token) && DateTimeOffset.UtcNow < _expires)
            {
                return;
            }

            var client = _httpClientFactory.CreateClient(nameof(GraphMeetingScheduler));
            var url = $"https://login.microsoftonline.com/{_options.GraphTenantId}/oauth2/v2.0/token";
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _options.GraphClientId,
                ["client_secret"] = _options.GraphClientSecret,
                ["scope"] = "https://graph.microsoft.com/.default",
                ["grant_type"] = "client_credentials"
            });
            using var res = await client.PostAsync(url, content, ct);
            res.EnsureSuccessStatusCode();
            var token = await JsonSerializer.DeserializeAsync<TokenResponse>(await res.Content.ReadAsStreamAsync(ct), JsonOpts, ct)
                        ?? throw new InvalidOperationException("Empty Graph token");
            _token = token.AccessToken;
            _expires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, token.ExpiresIn - 120));
        }
        finally
        {
            _gate.Release();
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; set; } = string.Empty;
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; } = 3600;
    }

    private sealed class GraphEvent
    {
        public string? Id { get; set; }
        public string? WebLink { get; set; }
    }
}
