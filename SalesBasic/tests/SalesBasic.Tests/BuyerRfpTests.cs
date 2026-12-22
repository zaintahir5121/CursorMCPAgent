using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class BuyerRfpTests
{
    [Fact]
    public void Keeps_a_requirement_with_the_chat_that_uploaded_it()
    {
        var source = BuyerRfp.Source("chat-1", "need.pdf");
        Assert.True(BuyerRfp.BelongsTo(source, "chat-1"));
        Assert.False(BuyerRfp.Visible(BuyerRfp.Vendor, source, "chat-2"));
        Assert.False(BuyerRfp.Visible(BuyerRfp.Vendor, source, null));
        Assert.True(BuyerRfp.Visible("handbook", "upload:notes.pdf", null));
    }

    [Fact]
    public void Reads_the_session_from_the_buyer_context()
    {
        var context = BuyerRfp.ContextLine("chat-9", "rfp.txt");
        Assert.Equal("chat-9", BuyerRfp.SessionFromContext(context));
    }

    [Fact]
    public void Allows_a_requirement_question_and_still_refuses_the_weather()
    {
        var session = new ConversationSession();
        session.Metadata["rfp-file"] = "need.pdf";

        var allowed = ConversationGuard.Check("Does this requirement need single sign-on?", session);
        Assert.True(allowed.Allowed);

        var refused = ConversationGuard.Check("What is the weather in Paris?", session);
        Assert.False(refused.Allowed);
    }

    [Fact]
    public void Allows_an_upload_request_before_a_file_is_attached()
    {
        var result = ConversationGuard.Check("I want to upload an RFP", new ConversationSession());
        Assert.True(result.Allowed);
    }
}
