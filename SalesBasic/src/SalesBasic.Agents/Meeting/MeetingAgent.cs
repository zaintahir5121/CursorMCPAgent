using System.Text;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Agents.Meeting;

public sealed class MeetingAgent(IMeetingScheduler scheduler, ICalendlyBooking calendly, IOptions<SalesBasicOptions> options) : IAgent
{
    public string Name => "meeting";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        return session.Stage is ConversationStage.BookMeeting or ConversationStage.Qualify
               || lower.Contains("book a meeting")
               || lower.Contains("schedule")
               || lower.Contains("available slot")
               || lower.Contains("recover meeting")
               || lower.StartsWith("slot-")
               || (session.OfferedSlots.Count > 0 && session.OfferedSlots.Any(s =>
                   lower.Contains(s.Id, StringComparison.OrdinalIgnoreCase)
                   || userMessage.Equals(s.Label, StringComparison.OrdinalIgnoreCase)
                   || lower.Contains(s.Label.Split('·')[0].Trim().ToLowerInvariant())));
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var lower = userMessage.ToLowerInvariant();

        if (lower.Contains("recover"))
        {
            if (options.Value.HasCalendly)
            {
                return await OfferCalendlyAsync(session, ct, recovered: true);
            }

            var recovered = await scheduler.RecoverAbandonedAsync(session.Prospect, ct);
            session.OfferedSlots = recovered;
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.BookMeeting,
                NextStage = ConversationStage.BookMeeting,
                MeetingSlots = recovered,
                Reply = "Looks like the earlier booking didn't finish — here are fresh times. Pick one and I'll lock it and notify sales.",
                QuickReplies = recovered.Select(s => s.Label).ToList()
            };
        }

        if (IsCalendlyConfirmation(lower)
            && session.Metadata.TryGetValue("schedulingUrl", out var offered)
            && !string.IsNullOrWhiteSpace(offered))
        {
            var booked = new BookedMeeting
            {
                SlotId = "calendly-pending",
                StartUtc = DateTimeOffset.UtcNow,
                EndUtc = DateTimeOffset.UtcNow.AddMinutes(options.Value.MeetingDurationMinutes),
                Owner = session.Prospect.TargetAccountOwner ?? "Calendly",
                CalendarUrl = offered,
                Status = "Booked on Calendly"
            };
            session.Meeting = booked;
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.ClosedWonPath,
                NextStage = ConversationStage.Handoff,
                Meeting = booked,
                TriggerCrmUpsert = true,
                TriggerHandoff = true,
                Reply = "I recorded the Calendly booking and handed it to sales. The exact time arrives when Calendly confirms.",
                QuickReplies = ["Ask another question", "Start over"]
            };
        }

        // Try book against offered slots. Calendly is the first path, so these slots stay for when it is not configured.
        if (!options.Value.HasCalendly && session.OfferedSlots.Count > 0)
        {
            var booked = await scheduler.BookAsync(userMessage, session.Prospect, session.OfferedSlots, ct);
            if (booked is not null)
            {
                session.Meeting = booked;
                session.ActiveGoal = SdrGoal.ClosedWonPath;
                return new AgentResult
                {
                    Agent = Name,
                    ActiveGoal = SdrGoal.ClosedWonPath,
                    NextStage = ConversationStage.Handoff,
                    Meeting = booked,
                    TriggerCrmUpsert = true,
                    TriggerHandoff = true,
                    Reply = $"Booked **{booked.StartUtc.ToLocalTime():ddd d MMM, h:mm tt}** with **{booked.Owner}**.\n\n" +
                            $"Calendar link: `{booked.CalendarUrl}`\n" +
                            $"Status: {booked.Status}\n" +
                            "I'll create/update the Salesforce lead and send a Slack-style briefing to the owner.",
                    QuickReplies = ["Ask another question", "Start over"]
                };
            }
        }

        if (string.IsNullOrWhiteSpace(session.Prospect.Email) || string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.Qualify,
                NextStage = ConversationStage.Qualify,
                Reply = "I can book a meeting in a few seconds — please share your **work email** and **company name** first.",
                QuickReplies = []
            };
        }

        if (session.Prospect.Qualification is QualificationStatus.Disqualified)
        {
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.Deflect,
                NextStage = ConversationStage.Deflected,
                Reply = "I can't put non-ICP visitors on the sales calendar, but I can still answer product questions from our public knowledge base.",
                QuickReplies = ["Ask about Salesforce", "Ask about Planview", "Browse knowledge"]
            };
        }

        if (options.Value.HasCalendly)
        {
            return await OfferCalendlyAsync(session, ct, recovered: false);
        }

        var slots = await scheduler.OfferSlotsAsync(session.Prospect, 3, ct);
        session.OfferedSlots = slots;
        session.ActiveGoal = SdrGoal.BookMeeting;

        var sb = new StringBuilder();
        sb.AppendLine("Here are the next open times with our sales team (Microsoft Graph calendar when configured):");
        sb.AppendLine();
        foreach (var slot in slots)
        {
            sb.AppendLine($"• {slot.Label}");
        }

        sb.AppendLine();
        sb.Append("Pick a slot to book instantly (Piper-style inbound conversion).");

        return new AgentResult
        {
            Agent = Name,
            ActiveGoal = SdrGoal.BookMeeting,
            NextStage = ConversationStage.BookMeeting,
            MeetingSlots = slots,
            Reply = sb.ToString().Trim(),
            QuickReplies = slots.Select(s => s.Label).Append("Talk to sales instead").ToList()
        };
    }

    private async Task<AgentResult> OfferCalendlyAsync(ConversationSession session, CancellationToken ct, bool recovered)
    {
        if (string.IsNullOrWhiteSpace(session.Prospect.Email) || string.IsNullOrWhiteSpace(session.Prospect.Company))
        {
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.Qualify,
                NextStage = ConversationStage.Qualify,
                Reply = "I can open Calendly in a few seconds — please share your **work email** and **company name** first.",
                QuickReplies = []
            };
        }

        var link = await calendly.PrepareLinkAsync(session.Prospect, session.SessionId, ct);
        if (string.IsNullOrWhiteSpace(link))
        {
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.BookMeeting,
                NextStage = ConversationStage.BookMeeting,
                Reply = "Calendly is turned on, but the scheduling link is missing. Set `CalendlySchedulingUrl` and ask me to book again.",
                QuickReplies = ["Talk to sales instead"]
            };
        }

        session.Metadata["schedulingUrl"] = link;
        var opening = recovered
            ? "The earlier booking did not finish. Here is a fresh Calendly link."
            : "Pick a time on Calendly. Your name and email are already filled in, and the booking comes back to this chat and to the seller.";
        var sb = new StringBuilder();
        sb.AppendLine("**Answer**");
        sb.AppendLine(opening);
        sb.AppendLine();
        sb.AppendLine("- Open the scheduler and choose a time.");
        sb.AppendLine("- When you are done, tap **I booked it**. Calendly also sends the time on its own.");
        sb.AppendLine();
        sb.AppendLine($"**Next:** [Open Calendly]({link})");
        return new AgentResult
        {
            Agent = Name,
            ActiveGoal = SdrGoal.BookMeeting,
            NextStage = ConversationStage.BookMeeting,
            SchedulingUrl = link,
            Reply = sb.ToString().Trim(),
            QuickReplies = ["I booked it", "Talk to sales instead"]
        };
    }

    private static bool IsCalendlyConfirmation(string lower) =>
        lower.Contains("i booked") || lower.Contains("booked it") || lower.Contains("booked on calendly");
}
