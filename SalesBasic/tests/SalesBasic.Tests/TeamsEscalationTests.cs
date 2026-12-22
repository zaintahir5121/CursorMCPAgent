using System.Text.Json;
using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class TeamsEscalationTests
{
    [Theory]
    [InlineData("Please speak to a human")]
    [InlineData("Call me about Planview")]
    [InlineData("I want a voice call")]
    [InlineData("connect to the person")]
    [InlineData("Please connect me to the team")]
    public void Recognises_a_human_or_call_request(string message)
    {
        Assert.True(TeamsEscalation.WantsHuman(message));
        Assert.True(ConversationGuard.Check(message, new ConversationSession()).Allowed);
    }

    [Fact]
    public void Allows_a_short_chat_answer_while_collecting_the_lead()
    {
        var session = new ConversationSession();
        session.Metadata["lead-ask"] = "name";
        Assert.True(ConversationGuard.Check("Maya Chen", session).Allowed);
        Assert.True(ConversationGuard.Check("Maya Chen", new ConversationSession()).Allowed);
    }

    [Fact]
    public void Builds_a_teams_call_link_for_the_buyer_phone()
    {
        Assert.Equal("+60312345678", TeamsEscalation.FindPhone("Call me on +60 3-1234 5678"));
        var url = TeamsEscalation.TeamsCallUrl("+60312345678");
        Assert.Equal("https://teams.microsoft.com/l/call/0/0?users=4%3A%2B60312345678", url);
    }

    [Fact]
    public void Teams_card_carries_the_transcript_and_call_action()
    {
        var packet = new HandoffPacket
        {
            SessionId = "abc",
            Prospect = new ProspectProfile
            {
                Company = "HelixOps",
                Email = "maya@helixops.example",
                Phone = "+60312345678"
            },
            Summary = "Buyer asked for a person.",
            TranscriptMarkdown = "Buyer: Please speak to a human\nSales Basic: I can hand this to Teams.",
            Slack = new SlackBriefing { Title = "New customer: HelixOps", Body = "Asked for a person." }
        };

        var json = JsonSerializer.Serialize(TeamsEscalation.Card(packet, "http://localhost:5283/handoffs.html", teamsConfigured: false));
        Assert.Contains("handoff.initiate", json);
        Assert.Contains("Please speak to a human", json);
        Assert.Contains("Call buyer in Teams", json);
        Assert.Contains("4%3A%2B60312345678", json);
    }

    [Fact]
    public void Buyer_is_told_when_teams_is_not_connected()
    {
        var reply = TeamsEscalation.BuyerReply(new HandoffPacket
        {
            Prospect = new ProspectProfile { Company = "HelixOps", Phone = "+60312345678" }
        }, teamsDelivered: false);

        Assert.Contains("Microsoft Teams", reply);
        Assert.Contains("+60312345678", reply);
        Assert.Contains("not connected", reply);
    }
}
