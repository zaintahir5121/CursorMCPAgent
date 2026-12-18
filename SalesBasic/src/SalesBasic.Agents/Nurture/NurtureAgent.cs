using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Agents.Nurture;

/// <summary>Piper-style nurture / PLG / content / closed-lost revival plays in-chat.</summary>
public sealed class NurtureAgent(IAccountGuideService guides, IKnowledgeSearch knowledge) : IAgent
{
    public string Name => "nurture";

    public bool CanHandle(ConversationSession session, string userMessage)
    {
        var lower = userMessage.ToLowerInvariant();
        return session.Stage == ConversationStage.Nurture
               || session.ActiveGoal == SdrGoal.Nurture
               || lower.Contains("whitepaper")
               || lower.Contains("webinar")
               || lower.Contains("content download")
               || lower.Contains("nurture")
               || lower.Contains("trial")
               || lower.Contains("plg")
               || lower.Contains("closed-lost")
               || lower.Contains("revive")
               || lower.Contains("upsell")
               || lower.Contains("cross-sell")
               || lower.Contains("event follow")
               || lower.Contains("maybe later");
    }

    public async Task<AgentResult> HandleAsync(ConversationSession session, string userMessage, CancellationToken ct = default)
    {
        var lower = userMessage.ToLowerInvariant();

        if (lower.Contains("trial") || lower.Contains("plg") || session.Prospect.IsTrialUser)
        {
            session.Prospect.IsTrialUser = true;
            var guide = guides.GetById("plg-trial");
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.Nurture,
                NextStage = ConversationStage.Nurture,
                Reply = $"{guide?.Greeting}\n\n" +
                        "**PLG onboarding checklist**\n" +
                        "1. Connect your Salesforce org / Planview workspace\n" +
                        "2. Import a sample opportunity → project flow\n" +
                        "3. Invite 3 stakeholders\n\n" +
                        "When usage looks product-qualified, I can surface you as a PQL to sales.",
                QuickReplies = ["Book a meeting", "Talk to my account manager", "Ask a product question"]
            };
        }

        if (lower.Contains("upsell") || lower.Contains("cross-sell") || session.Prospect.IsExistingCustomer)
        {
            session.Prospect.IsExistingCustomer = true;
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.LiveHandoff,
                NextStage = ConversationStage.Handoff,
                Reply = "For expansion, I can brief your Account Manager on add-ons (Agentforce, Hub integration, AdaptiveWork seats) and book an expansion slot.",
                QuickReplies = ["Book a meeting", "Talk to my account manager", "Recommend a package"]
            };
        }

        if (lower.Contains("closed-lost") || lower.Contains("revive") || lower.Contains("re-evaluation"))
        {
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.BookMeeting,
                NextStage = ConversationStage.BookMeeting,
                Reply = "Seeing renewed interest after a closed-lost opportunity — I can book a re-evaluation call with context from your prior evaluation.",
                QuickReplies = ["Book a meeting", "Recommend a package", "Ask about Salesforce"]
            };
        }

        if (lower.Contains("webinar") || lower.Contains("event"))
        {
            return new AgentResult
            {
                Agent = Name,
                ActiveGoal = SdrGoal.Nurture,
                NextStage = ConversationStage.Nurture,
                Reply = "**Event / webinar play**\n" +
                        "• Pre-event: I can register interest and send agenda highlights\n" +
                        "• During: book a booth / AE follow-up slot\n" +
                        "• Post-event: tailored follow-up based on sessions you care about (Salesforce, Planview, or integration)",
                QuickReplies = ["Book a meeting", "Register interest", "Ask another question"]
            };
        }

        // Content download / whitepaper style nurture
        var hits = await knowledge.SearchAsync(
            lower.Contains("planview") ? "Planview AdaptiveWork" : "Salesforce Agentforce Sales",
            lower.Contains("planview") ? "planview" : "salesforce",
            2,
            ct);

        var snippet = hits.FirstOrDefault()?.Snippet ?? "our public Salesforce & Planview guides";
        return new AgentResult
        {
            Agent = Name,
            ActiveGoal = SdrGoal.Nurture,
            NextStage = ConversationStage.Nurture,
            Reply = "**Content follow-up** (not a generic blast):\n\n" +
                    $"Based on what you're exploring, here's a contextual next read: {snippet}\n\n" +
                    "I can keep nurturing over email-style follow-ups in this chat, or book time when you're ready.",
            QuickReplies = ["Book a meeting", "Maybe later", "Recommend a package", "Ask another question"]
        };
    }
}
