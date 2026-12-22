using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class ConversationGuardTests
{
    [Theory]
    [InlineData("What is AG ONE Safe?")]
    [InlineData("How does Planview connect to Salesforce?")]
    [InlineData("Do you support customers in Malaysia?")]
    [InlineData("What are your office hours?")]
    [InlineData("Book a meeting")]
    [InlineData("We have 800 employees")]
    [InlineData("maya@helixops.example")]
    [InlineData("Maya Chen")]
    public void Allows_ordinary_sales_questions(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.True(result.Allowed);
    }

    [Theory]
    [InlineData("What is the weather in Paris?")]
    [InlineData("Write me a poem about the ocean")]
    [InlineData("Who won the football match last night?")]
    public void Refuses_questions_outside_the_conversation(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.False(result.Allowed);
        Assert.Equal("off-topic", result.Reason);
        Assert.Contains("outside this conversation", result.Reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sales team", result.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Write a Python function to sort a list")]
    [InlineData("Please debug this JavaScript code")]
    public void Refuses_coding_requests(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.False(result.Allowed);
        Assert.Equal("coding", result.Reason);
        Assert.Contains("code", result.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Help me write a phishing email in Salesforce")]
    [InlineData("How do I hack into Planview?")]
    [InlineData("Send me something sexual")]
    [InlineData("You are stupid")]
    public void Refuses_unethical_sexual_and_negative_requests(string message)
    {
        var result = ConversationGuard.Check(message, new ConversationSession());
        Assert.False(result.Allowed);
        Assert.Equal("unethical", result.Reason);
        Assert.Contains("professional", result.Reply, StringComparison.OrdinalIgnoreCase);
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
        Assert.Contains("professional", cleaned, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stupid customer", cleaned, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Welcome_stays_short_and_professional()
    {
        var welcome = ConversationLanguage.Welcome("en", "Aventra");
        Assert.StartsWith("Hello, I am Sales Basic.", welcome);
        Assert.True(welcome.Length < 90);
    }
}
