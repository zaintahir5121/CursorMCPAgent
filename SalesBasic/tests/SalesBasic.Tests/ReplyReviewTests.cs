using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class ReplyReviewTests
{
    [Fact]
    public void Reads_a_judgement_that_keeps_the_draft()
    {
        var judgement = ReplyReview.Parse("""{"makesSense": true}""");
        Assert.True(judgement.MakesSense);
        Assert.Null(judgement.Reply);
    }

    [Fact]
    public void Reads_a_corrected_reply()
    {
        var judgement = ReplyReview.Parse("Here is the check:\n{\"makesSense\": false, \"reply\": \"Planview helps the company plan and deliver work.\"}");
        Assert.False(judgement.MakesSense);
        Assert.Equal("Planview helps the company plan and deliver work.", judgement.Reply);
    }

    [Fact]
    public void Reviews_a_product_answer_and_skips_a_lead_question()
    {
        var session = new ConversationSession();
        Assert.True(ReplyReview.ShouldReview("knowledge", session));
        session.Metadata["lead-ask"] = "name";
        Assert.False(ReplyReview.ShouldReview("knowledge", session));
        Assert.False(ReplyReview.ShouldReview("guard", new ConversationSession()));
    }

    [Fact]
    public void Allows_a_buying_question_after_planview()
    {
        var session = new ConversationSession();
        session.Messages.Add(new ChatMessage { Role = "user", Content = "How does plan view work?" });
        Assert.True(ConversationGuard.Check("What should we buy?", session).Allowed);
        Assert.True(ConversationGuard.Check("What should we buy?", new ConversationSession()).Allowed);
    }
}
