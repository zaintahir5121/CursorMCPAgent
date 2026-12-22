using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Sales;

namespace SalesBasic.Infrastructure.Ai;

/// <summary>
/// Asks the model whether the draft reply answers the buyer. A reply that does not
/// make sense is replaced with a short, complete sales answer.
/// </summary>
public sealed class LlmReplyReviewer(AzureOpenAiClient ai, ILogger<LlmReplyReviewer> logger) : IReplyReviewer
{
    public async Task<string> ReviewAsync(
        string question,
        string reply,
        string agent,
        string? language,
        string? conversation,
        CancellationToken ct = default)
    {
        var draft = (reply ?? string.Empty).Trim();
        if (draft.Length == 0 || !ai.IsConfigured)
        {
            return draft;
        }

        var judged = await ai.ChatAsync(
            """
            You check a sales reply before the customer sees it.
            Decide if the draft answers the customer's question and makes sense in the conversation.
            A reply does not make sense when it refuses an in-scope sales question, answers a different product, stops mid-sentence, or does not address what was asked.
            Reply with JSON only:
            {"makesSense": true}
            or
            {"makesSense": false, "reply": "the corrected reply"}
            The corrected reply uses this format: two or three complete professional sentences, the first sentence answers the question, no heading, no bullet list, and a full stop at the end. Do not write code, and do not use sexual or abusive language.
            Do not invent a price, a feature, or a CRM record. Keep the same language as the draft.
            """,
            $"Customer question: {question}\nConversation: {conversation}\nAgent: {agent}\nLanguage: {language ?? "en"}\nDraft reply: {draft}",
            ct,
            280);

        var judgement = ReplyReview.Parse(judged);
        if (judgement.MakesSense && ReplyReview.LooksFinished(draft))
        {
            return draft;
        }

        if (!string.IsNullOrWhiteSpace(judgement.Reply) && ReplyReview.LooksFinished(judgement.Reply))
        {
            logger.LogInformation("Reply review replaced a draft that did not make sense");
            return ConversationGuard.CleanReply(SalesReplyStyle.AsPlainChat(judgement.Reply), language ?? "en");
        }

        if (ReplyReview.LooksFinished(draft) && judgement.MakesSense)
        {
            return draft;
        }

        logger.LogInformation("Reply review used the consistent fallback");
        return ReplyReview.ConsistentFallback(question, language);
    }
}
