using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Calendar;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Calendar;

public sealed class CalendlyBookingService(
    IOptions<SalesBasicOptions> options,
    IHttpClientFactory httpClientFactory,
    ILogger<CalendlyBookingService> logger) : ICalendlyBooking
{
    public async Task<string?> PrepareLinkAsync(ProspectProfile prospect, string sessionId, CancellationToken ct = default)
    {
        var live = options.Value;
        var url = live.CalendlySchedulingUrl;
        if (!string.IsNullOrWhiteSpace(live.CalendlyApiToken))
        {
            var created = await TrySingleUseAsync(live, ct);
            if (!string.IsNullOrWhiteSpace(created))
            {
                url = created;
            }
        }

        return CalendlyLinks.WithGuest(url, prospect.FullName, prospect.Email, prospect.Company, sessionId);
    }

    private async Task<string?> TrySingleUseAsync(SalesBasicOptions live, CancellationToken ct)
    {
        try
        {
            var client = httpClientFactory.CreateClient(nameof(CalendlyBookingService));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", live.CalendlyApiToken);
            var eventType = live.CalendlyEventTypeUri;
            if (string.IsNullOrWhiteSpace(eventType))
            {
                using var me = await client.GetAsync("https://api.calendly.com/users/me", ct);
                if (!me.IsSuccessStatusCode) return null;
                using var meDoc = JsonDocument.Parse(await me.Content.ReadAsStringAsync(ct));
                var userUri = meDoc.RootElement.GetProperty("resource").GetProperty("uri").GetString();
                if (string.IsNullOrWhiteSpace(userUri)) return null;
                using var types = await client.GetAsync(
                    $"https://api.calendly.com/event_types?user={Uri.EscapeDataString(userUri)}&active=true&count=1",
                    ct);
                if (!types.IsSuccessStatusCode) return null;
                using var typesDoc = JsonDocument.Parse(await types.Content.ReadAsStringAsync(ct));
                var collection = typesDoc.RootElement.GetProperty("collection");
                if (collection.GetArrayLength() == 0) return null;
                eventType = collection[0].GetProperty("uri").GetString();
            }

            if (string.IsNullOrWhiteSpace(eventType)) return null;
            using var created = await client.PostAsJsonAsync(
                "https://api.calendly.com/scheduling_links",
                new { max_event_count = 1, owner = eventType, owner_type = "EventType" },
                ct);
            if (!created.IsSuccessStatusCode)
            {
                logger.LogWarning("Calendly scheduling link was not created ({Status}). The public URL is used instead.", created.StatusCode);
                return null;
            }

            using var doc = JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
            return doc.RootElement.GetProperty("resource").GetProperty("booking_url").GetString();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            logger.LogWarning(ex, "Calendly scheduling link was not created. The public URL is used instead.");
            return null;
        }
    }
}

public sealed class CalendlyWebhookHandler(
    ISessionStore sessions,
    ISalesNotifier notifier,
    IOptions<SalesBasicOptions> options)
{
    public bool Authorize(string? signatureHeader, string body, DateTimeOffset now) =>
        CalendlyLinks.SignatureValid(signatureHeader, body, options.Value.CalendlyWebhookSigningKey, now);

    public async Task<bool> ApplyAsync(string body, CancellationToken ct = default)
    {
        var invitee = CalendlyLinks.ReadInvitee(body);
        if (invitee is null || !invitee.Event.Equals("invitee.created", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ConversationSession? session = null;
        if (!string.IsNullOrWhiteSpace(invitee.SessionId))
        {
            session = await sessions.FindAsync(invitee.SessionId, ct);
        }

        if (session is null && !string.IsNullOrWhiteSpace(invitee.Email))
        {
            var recent = await sessions.ListAsync(40, ct);
            session = recent.FirstOrDefault(s =>
                string.Equals(s.Prospect.Email, invitee.Email, StringComparison.OrdinalIgnoreCase));
        }

        if (session is null)
        {
            return false;
        }

        var start = invitee.StartUtc ?? DateTimeOffset.UtcNow;
        var end = invitee.EndUtc ?? start.AddMinutes(options.Value.MeetingDurationMinutes);
        var who = string.IsNullOrWhiteSpace(invitee.Name) ? session.Prospect.FullName : invitee.Name;
        if (!string.IsNullOrWhiteSpace(who))
        {
            session.Prospect.FullName ??= who;
        }

        if (!string.IsNullOrWhiteSpace(invitee.Email))
        {
            session.Prospect.Email ??= invitee.Email;
        }

        session.Meeting = new BookedMeeting
        {
            SlotId = "calendly",
            StartUtc = start,
            EndUtc = end,
            Owner = session.Prospect.TargetAccountOwner ?? invitee.EventName ?? "Calendly",
            CalendarUrl = session.Metadata.GetValueOrDefault("schedulingUrl") ?? invitee.EventUri ?? "",
            Status = "Booked on Calendly"
        };
        session.Stage = ConversationStage.BookMeeting;
        session.ActiveGoal = SdrGoal.BookMeeting;
        session.Metadata.Remove("schedulingUrl");
        session.Messages.Add(new ChatMessage
        {
            Role = "assistant",
            Agent = "meeting",
            Content = $"**Answer**\nCalendly booked **{start.ToLocalTime():ddd d MMM, h:mm tt}** for {session.Prospect.Company ?? session.Prospect.Email ?? "this buyer"}.\n\n- The seller can see that time on the handoff.\n\n**Next:** Talk to sales if you want the lead opened now."
        });
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await sessions.SaveAsync(session, ct);
        await notifier.NotifyEventAsync(new SalesTeamAlert
        {
            Kind = "meeting",
            Title = $"Calendly · {session.Prospect.Company ?? invitee.Email ?? session.SessionId}",
            Body = $"{who ?? invitee.Email} booked {start:u} on Calendly.",
            SessionId = session.SessionId,
            CustomerName = session.Prospect.Company
        }, ct);
        return true;
    }
}
