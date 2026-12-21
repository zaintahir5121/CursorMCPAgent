using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class ConversationLanguageTests
{
    [Theory]
    [InlineData("What is Agentforce?", "auto", "en")]
    [InlineData("Apakah Agentforce dan bagaimana ia membantu jurujual?", "auto", "ms")]
    [InlineData("Agentforce کیا ہے؟", "auto", "ur")]
    [InlineData("What is Agentforce?", "ms", "ms")]
    [InlineData("Apa itu Planview?", "ur-PK", "ur")]
    public void Detects_the_customer_language(string message, string requested, string expected)
    {
        Assert.Equal(expected, ConversationLanguage.Detect(message, requested));
    }

    [Fact]
    public void Malay_and_Urdu_use_their_speech_voices()
    {
        Assert.Equal("ms-MY", ConversationLanguage.Locale("ms"));
        Assert.Equal("ms-MY-YasminNeural", ConversationLanguage.Voice("ms"));
        Assert.Equal("ur-PK", ConversationLanguage.Locale("ur"));
        Assert.Equal("ur-PK-UzmaNeural", ConversationLanguage.Voice("ur"));
        Assert.Contains("Bahasa Melayu", ConversationLanguage.ReplyInstruction("ms"));
        Assert.Contains("Urdu", ConversationLanguage.ReplyInstruction("ur"));
    }

    [Fact]
    public void Urdu_product_names_are_added_for_search()
    {
        var search = ConversationLanguage.SearchText("پلان ویو کیا ہے؟");
        Assert.Contains("Planview", search);
    }

    [Fact]
    public void Buyer_language_is_not_repeated_as_a_survey_note()
    {
        var context = "Language: ms\nLanguage note: " + ConversationLanguage.ReplyInstruction("ms");
        var woven = CustomerSurvey.Weave("Planview AdaptiveWork membantu pasukan projek.", context);
        Assert.Equal("Planview AdaptiveWork membantu pasukan projek.", woven);
        Assert.Equal("ms", ConversationLanguage.FromContext(context, "What is Planview?"));
    }
}
