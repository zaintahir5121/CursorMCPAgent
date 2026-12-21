using SalesBasic.Core.Models;
using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class SalesUseCaseTests
{
    [Fact]
    public void Qualified_company_creates_lead_account_and_contact()
    {
        var plan = SalesUseCase.Detect(Session(company: "Cedar Ridge Tools", employees: 800));
        Assert.NotNull(plan);
        Assert.Equal("qualified-buyer", plan.Id);
        Assert.True(plan.CreateLead);
        Assert.True(plan.CreateAccount);
        Assert.True(plan.CreateContact);
        Assert.False(plan.CreateOpportunity);
    }

    [Fact]
    public void Recommended_package_creates_an_opportunity()
    {
        var session = Session(company: "Cedar Ridge Tools", employees: 80);
        session.Recommendation = new RecommendationResult { Title = "AG ONE Safe", PackageId = "agone-safe" };
        var plan = SalesUseCase.Detect(session);
        Assert.Equal("recommended-package", plan?.Id);
        Assert.True(plan?.CreateOpportunity);
        Assert.Contains("AG ONE Safe", plan?.OpportunityName);
    }

    [Fact]
    public void Renewal_request_creates_a_renewal_opportunity_and_task()
    {
        var session = Session(company: "Cedar Ridge Tools", employees: 80);
        session.Messages.Add(new ChatMessage { Role = "user", Content = "We need to renew the subscription." });
        var plan = SalesUseCase.Detect(session);
        Assert.Equal("renewal", plan?.Id);
        Assert.True(plan?.CreateOpportunity);
        Assert.True(plan?.CreateTask);
    }

    [Fact]
    public void Company_name_alone_does_not_start_a_renewal()
    {
        var session = Session(company: "Harbor Renewal Co", employees: 80);
        session.Messages.Add(new ChatMessage { Role = "user", Content = "we are Harbor Renewal Co" });
        Assert.Null(SalesUseCase.Detect(session));
    }

    [Fact]
    public void Disqualified_visitor_creates_nothing()
    {
        var session = Session(company: "Campus Lab", employees: 800);
        session.Prospect.Qualification = QualificationStatus.Disqualified;
        Assert.Null(SalesUseCase.Detect(session));
    }

    private static ConversationSession Session(string company, int employees) => new()
    {
        Prospect = new ProspectProfile
        {
            Company = company,
            EmployeeCount = employees,
            Email = "buyer@example.com"
        }
    };
}
