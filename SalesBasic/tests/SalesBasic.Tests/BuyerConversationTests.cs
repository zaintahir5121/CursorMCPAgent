using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class BuyerConversationTests
{
    [Fact]
    public void Capture_remembers_company_pain_and_question()
    {
        var session = new ConversationSession();
        session.Prospect.Company = "HelixOps";
        session.Prospect.Email = "maya@helixops.example";
        session.Prospect.EmployeeCount = 1200;
        session.Messages.Add(new ChatMessage { Role = "user", Content = "My name is Maya Chen. We lose forecast accuracy in Salesforce." });
        session.Messages.Add(new ChatMessage { Role = "user", Content = "What is Agentforce?" });

        var memory = BuyerConversation.Capture(null, session);

        Assert.Equal("email:maya@helixops.example", memory.MemoryKey);
        Assert.Equal("HelixOps", memory.Company);
        Assert.Equal(1200, memory.EmployeeCount);
        Assert.Contains("forecast", memory.PainPoint, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(memory.Questions, question => question.Contains("Agentforce", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("HelixOps", memory.Summary);
    }

    [Fact]
    public void Apply_restores_empty_prospect_fields()
    {
        var session = new ConversationSession();
        var memory = new BuyerMemory
        {
            FullName = "Maya Chen",
            Company = "HelixOps",
            PainPoint = "forecast accuracy",
            Interest = "Salesforce",
            EmployeeCount = 1200
        };

        BuyerConversation.Apply(memory, session);

        Assert.Equal("Maya Chen", session.Prospect.FullName);
        Assert.Equal("HelixOps", session.Prospect.Company);
        Assert.Equal("forecast accuracy", session.Prospect.PainPoint);
        Assert.Equal(VendorFocus.Salesforce, session.Prospect.Interest);
        Assert.Equal(1200, session.Prospect.EmployeeCount);
    }

    [Fact]
    public void Prompt_includes_remembered_pain_and_prior_turn()
    {
        var session = new ConversationSession();
        session.Prospect.Company = "HelixOps";
        session.Prospect.PainPoint = "forecast accuracy";
        session.Messages.Add(new ChatMessage { Role = "user", Content = "What did I tell you?" });
        var memory = BuyerConversation.Capture(null, session);

        var prompt = BuyerConversation.PromptContext(session, memory);

        Assert.Contains("forecast accuracy", prompt);
        Assert.Contains("Buyer: What did I tell you?", prompt);
        Assert.DoesNotContain("Agent:", prompt);
        Assert.Contains("Do not ask again", prompt);
    }

    [Fact]
    public void Spoken_text_strips_markdown_and_ssml_escapes()
    {
        var spoken = SpokenSalesText.ForSpeech("**Agentforce** helps [Salesforce](https://example.com) sellers.");
        Assert.Equal("Agentforce helps Salesforce sellers.", spoken);

        var ssml = SpokenSalesText.ToSsml("Use <Sales Cloud> & Agentforce.", "en-US-AvaNeural", friendlyStyle: true);
        Assert.Contains("en-US-AvaNeural", ssml);
        Assert.Contains("&lt;Sales Cloud&gt;", ssml);
        Assert.Contains("&amp;", ssml);
        Assert.DoesNotContain("<Sales Cloud>", ssml);

        var hd = SpokenSalesText.ToSsml("Planview helps the team.", "en-US-Ava:DragonHDLatestNeural", friendlyStyle: true);
        Assert.Contains("en-US-Ava:DragonHDLatestNeural", hd);
        Assert.DoesNotContain("express-as", hd);
    }
}
