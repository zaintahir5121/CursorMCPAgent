using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class SalesHandoffEmailTests
{
    [Fact]
    public void Designed_email_includes_the_buyer_and_the_chosen_time()
    {
        var session = new ConversationSession
        {
            Prospect = new ProspectProfile
            {
                FullName = "Maya Chen",
                Email = "maya@helixops.example",
                Company = "HelixOps",
                Phone = "+60312345678",
                PainPoint = "Forecast accuracy"
            },
            Meeting = new BookedMeeting
            {
                StartUtc = new DateTimeOffset(2026, 12, 23, 15, 0, 0, TimeSpan.Zero),
                Owner = "Sales team"
            }
        };

        var html = SalesHandoffEmail.Html(session, "Buyer: Please connect me to the team.");
        Assert.Contains("Maya Chen", html);
        Assert.Contains("HelixOps", html);
        Assert.Contains("Forecast accuracy", html);
        Assert.Contains("Chosen time", html);
        Assert.Contains("Aventra Group", html);
        Assert.Equal("zain.abbas@aventragroup.com", SalesHandoffEmail.Inbox(null));
        Assert.Contains("HelixOps", SalesHandoffEmail.Subject(session));
    }
}
