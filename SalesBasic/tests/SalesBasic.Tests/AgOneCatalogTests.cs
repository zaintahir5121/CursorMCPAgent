using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class AgOneCatalogTests
{
    [Theory]
    [InlineData("What is AG ONE Safe?", true)]
    [InlineData("Tell me about AG ONE Hire", true)]
    [InlineData("Which marketplace products do you sell?", true)]
    [InlineData("What is Agentforce?", false)]
    public void Recognises_marketplace_questions(string message, bool expected)
    {
        Assert.Equal(expected, AgOneCatalog.Mentions(message));
    }

    [Fact]
    public void Welcome_names_the_marketplace()
    {
        var welcome = ConversationLanguage.Welcome("en", "Aventra");
        Assert.Contains("marketplace", welcome, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Planview", welcome, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Salesforce", welcome, StringComparison.OrdinalIgnoreCase);
        Assert.True(welcome.Length < 90);
    }
}
