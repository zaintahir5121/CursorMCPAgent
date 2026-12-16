using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Agents.DependencyInjection;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Calendar;
using SalesBasic.Core.Models;
using SalesBasic.Infrastructure.Calendar;
using SalesBasic.Infrastructure.DependencyInjection;
using Xunit;

namespace SalesBasic.Tests;

public class CalendlyTests
{
    [Fact]
    public void Scheduling_link_carries_the_guest_and_the_session()
    {
        var link = CalendlyLinks.WithGuest(
            "https://calendly.com/avantra/sales-intro",
            "Jordan Lee",
            "jordan@northstar.example",
            "Northstar",
            "session-1");

        Assert.NotNull(link);
        Assert.Contains("utm_source=salesbasic", link, StringComparison.Ordinal);
        Assert.Contains("utm_content=session-1", link, StringComparison.Ordinal);
        Assert.Contains("email=jordan%40northstar.example", link, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name=Jordan%20Lee", link, StringComparison.Ordinal);
        Assert.Contains("utm_campaign=Northstar", link, StringComparison.Ordinal);
    }

    [Fact]
    public void Webhook_signature_accepts_a_fresh_body_and_rejects_a_changed_one()
    {
        const string key = "whsec-test";
        const string body = """{"event":"invitee.created","payload":{"email":"jordan@northstar.example"}}""";
        var now = DateTimeOffset.UtcNow;
        var stamp = now.ToUnixTimeSeconds().ToString();
        var signature = CalendlyLinks.Sign($"{stamp}.{body}", key);
        var header = $"t={stamp},v1={signature}";

        Assert.True(CalendlyLinks.SignatureValid(header, body, key, now));
        Assert.False(CalendlyLinks.SignatureValid(header, body + " ", key, now));
        Assert.False(CalendlyLinks.SignatureValid(header, body, key, now.AddMinutes(10)));
        Assert.False(CalendlyLinks.SignatureValid(header, body, "", now));
    }

    [Fact]
    public void Invitee_payload_keeps_the_session_and_the_time()
    {
        const string body = """
        {
          "event": "invitee.created",
          "payload": {
            "email": "jordan@northstar.example",
            "name": "Jordan Lee",
            "tracking": { "utm_content": "abc123" },
            "scheduled_event": {
              "name": "Sales intro",
              "start_time": "2026-12-20T15:00:00Z",
              "end_time": "2026-12-20T15:30:00Z",
              "uri": "https://api.calendly.com/scheduled_events/evt1"
            }
          }
        }
        """;

        var invitee = CalendlyLinks.ReadInvitee(body);
        Assert.NotNull(invitee);
        Assert.Equal("invitee.created", invitee!.Event);
        Assert.Equal("abc123", invitee.SessionId);
        Assert.Equal("jordan@northstar.example", invitee.Email);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero), invitee.StartUtc);
    }

    [Fact]
    public async Task Book_a_meeting_opens_calendly_and_the_webhook_records_the_time()
    {
        await using var sp = BuildProvider();
        var coordinator = sp.GetRequiredService<ICoordinator>();
        var start = await coordinator.StartAsync();
        await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "We are Northstar, jordan@northstar.example"
        });

        var offer = await coordinator.HandleAsync(new ChatRequest
        {
            SessionId = start.SessionId,
            Message = "Book a meeting"
        });

        Assert.Equal("meeting", offer.Agent);
        Assert.NotNull(offer.SchedulingUrl);
        Assert.Contains("calendly.com/avantra/sales-intro", offer.SchedulingUrl, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(start.SessionId, offer.SchedulingUrl, StringComparison.Ordinal);
        Assert.Contains("jordan%40northstar.example", offer.SchedulingUrl, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(offer.MeetingSlots);

        var body = JsonSerializer.Serialize(new
        {
            @event = "invitee.created",
            payload = new
            {
                email = "jordan@northstar.example",
                name = "Jordan Lee",
                tracking = new { utm_content = start.SessionId },
                scheduled_event = new
                {
                    name = "Sales intro",
                    start_time = "2026-12-20T15:00:00Z",
                    end_time = "2026-12-20T15:30:00Z",
                    uri = "https://api.calendly.com/scheduled_events/evt1"
                }
            }
        });
        var handler = sp.GetRequiredService<CalendlyWebhookHandler>();
        var now = DateTimeOffset.UtcNow;
        var stamp = now.ToUnixTimeSeconds().ToString();
        var header = $"t={stamp},v1={CalendlyLinks.Sign($"{stamp}.{body}", "whsec-test")}";
        Assert.True(handler.Authorize(header, body, now));
        Assert.True(await handler.ApplyAsync(body));

        var session = await sp.GetRequiredService<ISessionStore>().FindAsync(start.SessionId);
        Assert.NotNull(session?.Meeting);
        Assert.Equal("calendly", session!.Meeting!.SlotId);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero), session.Meeting.StartUtc);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        var dataPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));
        var tempRoot = Path.Combine(Path.GetTempPath(), "salesbasic-calendly-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var configPath = Path.Combine(tempRoot, "appsettings.json");
        File.WriteAllText(configPath, $$"""
        {
          "SalesBasic": {
            "DataPath": "{{dataPath.Replace("\\", "\\\\")}}",
            "SessionStorePath": "{{Path.Combine(tempRoot, "sessions").Replace("\\", "\\\\")}}",
            "CrmStorePath": "{{Path.Combine(tempRoot, "crm").Replace("\\", "\\\\")}}",
            "AnalyticsPath": "{{Path.Combine(tempRoot, "analytics").Replace("\\", "\\\\")}}",
            "UploadsPath": "{{Path.Combine(tempRoot, "uploads").Replace("\\", "\\\\")}}",
            "LocalVectorPath": "{{Path.Combine(tempRoot, "vectors").Replace("\\", "\\\\")}}",
            "ConnectionsPath": "{{Path.Combine(tempRoot, "connections").Replace("\\", "\\\\")}}",
            "IntegrationSettingsPath": "{{Path.Combine(tempRoot, "integration-settings.json").Replace("\\", "\\\\")}}",
            "AllowDemoIntegrations": true,
            "PublicBaseUrl": "http://localhost:5088",
            "CalendlySchedulingUrl": "https://calendly.com/avantra/sales-intro",
            "CalendlyWebhookSigningKey": "whsec-test"
          }
        }
        """);

        var config = new ConfigurationBuilder().AddJsonFile(configPath).Build();
        services.AddLogging(b => b.AddDebug());
        services.AddSingleton<IConfiguration>(config);
        services.AddSalesBasicInfrastructure(config);
        services.AddSalesBasicAgents();
        return services.BuildServiceProvider();
    }
}
