using System.Text;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Meeting;

public sealed class MeetingAgent(IMeetingScheduler scheduler) : IAgent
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

        // Try book against offered slots
        if (session.OfferedSlots.Count > 0)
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
}
