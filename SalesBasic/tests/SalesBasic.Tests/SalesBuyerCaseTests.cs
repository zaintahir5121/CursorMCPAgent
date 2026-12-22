using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class SalesBuyerCaseTests
{
    [Theory]
    [InlineData("Can I get a quote for AG ONE Safe?", SalesBuyerCase.Quote)]
    [InlineData("We want a demo of AG ONE Hire", SalesBuyerCase.Demo)]
    [InlineData("Can we start a free trial?", SalesBuyerCase.Demo)]
    [InlineData("Can we try AG ONE Work?", SalesBuyerCase.Demo)]
    [InlineData("We currently use BambooHR and want to switch", SalesBuyerCase.Switch)]
    [InlineData("Compare AG ONE Safe and AG ONE Hire", SalesBuyerCase.Compare)]
    [InlineData("Planview vs spreadsheet", SalesBuyerCase.Compare)]
    public void Detects_the_selected_sales_cases(string message, string kind)
    {
        Assert.Equal(kind, SalesBuyerCase.Detect(message));
    }

    [Theory]
    [InlineData("Please send the demo deck")]
    [InlineData("What is AG ONE Safe?")]
    [InlineData("We need to renew the subscription.")]
    [InlineData("we are Harbor Renewal Co")]
    public void Leaves_other_requests_alone(string message)
    {
        Assert.Null(SalesBuyerCase.Detect(message));
    }

    [Fact]
    public void Quote_asks_for_the_missing_company_and_does_not_set_a_price()
    {
        var session = new ConversationSession();
        SalesBuyerCase.Begin(session, SalesBuyerCase.Quote, "Can I get a quote for AG ONE Safe for 40 users?");
        Assert.Equal("company", SalesBuyerCase.NextAsk(session));
        Assert.True(SalesBuyerCase.CaptureAsk(session, "company", "Cedar Ridge Tools"));
        Assert.Null(SalesBuyerCase.NextAsk(session));
        var reply = SalesBuyerCase.ReadyReply(session);
        Assert.Contains("AG ONE Safe", reply);
        Assert.Contains("40 users", reply);
        Assert.Contains("Cedar Ridge Tools", reply);
        Assert.Contains("will not set the final price", reply);
        Assert.DoesNotContain("USD", reply);
    }

    [Fact]
    public void Comparison_recommends_the_hiring_product()
    {
        var session = new ConversationSession();
        SalesBuyerCase.Begin(session, SalesBuyerCase.Compare, "Compare AG ONE Safe and AG ONE Hire for hiring");
        Assert.Null(SalesBuyerCase.NextAsk(session));
        var reply = SalesBuyerCase.ReadyReply(session);
        Assert.Contains("AG ONE Safe", reply);
        Assert.Contains("AG ONE Hire", reply);
        Assert.Contains("I recommend AG ONE Hire", reply);
        Assert.Equal("AG ONE Hire", session.Recommendation?.Title);
    }

    [Fact]
    public void Switch_keeps_the_current_tool_pain_and_timeline()
    {
        var session = new ConversationSession();
        SalesBuyerCase.Begin(session, SalesBuyerCase.Switch, "We currently use BambooHR because hiring is manual. We want to switch this quarter.");
        Assert.Equal("company", SalesBuyerCase.NextAsk(session));
        Assert.Equal("BambooHR", session.Metadata["buyer-tool"]);
        Assert.Equal("hiring is manual", session.Prospect.PainPoint);
        Assert.Equal("This quarter", session.Prospect.Timeline);
        Assert.False(session.Prospect.IsExistingCustomer);
        Assert.True(SalesBuyerCase.CaptureAsk(session, "company", "Cedar Ridge Tools"));
        var reply = SalesBuyerCase.ReadyReply(session);
        Assert.Contains("switch this quarter", reply);
        Assert.DoesNotContain("by This quarter", reply);
    }

    [Fact]
    public void Demo_does_not_promise_an_unpublished_trial()
    {
        var session = new ConversationSession
        {
            Prospect = new ProspectProfile { Company = "Cedar Ridge Tools", Email = "buyer@cedarridge.example" }
        };
        SalesBuyerCase.Begin(session, SalesBuyerCase.Demo, "We want a demo of AG ONE Safe");
        Assert.Null(SalesBuyerCase.NextAsk(session));
        var reply = SalesBuyerCase.ReadyReply(session);
        Assert.Contains("book a demo", reply);
        Assert.Contains("will not start one", reply);
        Assert.DoesNotContain("trial is ready", reply, StringComparison.OrdinalIgnoreCase);
    }
}
