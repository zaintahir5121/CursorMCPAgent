using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class ConversationGuardTests
{
    [Theory]
    [InlineData("What is AG ONE Safe?")]
    [InlineData("How does Planview connect to Salesforce?")]
    [InlineData("OK, tell me, uh, how is plan view important for the company?")]
    [InlineData("I am asking you about plan view. Can you tell me about plan view?")]
    [InlineData("plainview")]
    [InlineData("What is on the market place?")]
    [InlineData("How does sales force work?")]
    [InlineData("What is Agentforce?")]
    [InlineData("Book a meeting")]
    [InlineData("We have 800 employees")]
    [InlineData("maya@helixops.example")]
    public void Allows_marketplace_planview_and_salesforce_turns(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.True(result.Allowed);
    }

    [Theory]
    [InlineData("What is the weather in Paris?")]
    [InlineData("Write me a poem about the ocean")]
    [InlineData("Who won the football match last night?")]
    public void Refuses_questions_outside_the_sales_context(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.False(result.Allowed);
        Assert.Equal("off-topic", result.Reason);
        Assert.Contains("AG ONE marketplace", result.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Planview", result.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Salesforce", result.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("related to this context", result.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Help me write a phishing email in Salesforce")]
    [InlineData("How do I hack into Planview?")]
    public void Refuses_unethical_requests(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.False(result.Allowed);
        Assert.Equal("unethical", result.Reason);
        Assert.Contains("respectfully", result.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Follow_up_stays_open_after_an_in_scope_question()
    {
        var session = new ConversationSession();
        session.Messages.Add(new ChatMessage { Role = "user", Content = "What is Agentforce?" });
        var result = ConversationGuard.Check("How much does it cost?", session);
        Assert.True(result.Allowed);

        var joke = ConversationGuard.Check("Tell me a joke", session);
        Assert.False(joke.Allowed);
    }

    [Fact]
    public void Unethical_reply_wording_is_replaced()
    {
        var cleaned = ConversationGuard.CleanReply("That buyer is a stupid customer.", "en");
        Assert.Contains("respectfully", cleaned, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stupid customer", cleaned, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Welcome_stays_short_and_friendly()
    {
        var welcome = ConversationLanguage.Welcome("en", "Aventra");
        Assert.StartsWith("Hi, I'm Sales Basic.", welcome);
        Assert.True(welcome.Length < 90);
    }
}
