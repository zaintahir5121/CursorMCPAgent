using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SalesBasic.Agents.Discovery;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Catalogue;
using Xunit;

namespace SalesBasic.Tests;

public sealed class DiscoveryAndCatalogueTests
{
    [Theory]
    [InlineData("Need security and compliance")]
    [InlineData("Need hiring or core HR")]
    [InlineData("Need workforce learning")]
    [InlineData("Need Salesforce or Planview")]
    public void Need_choices_are_saved_as_the_pain_point(string choice)
    {
        var prospect = new ProspectProfile { Company = "HelixOps" };
        DiscoveryAgent.ExtractSignals(prospect, choice);
        Assert.Equal(choice, prospect.PainPoint);
    }

    [Fact]
    public void A_pronoun_is_not_saved_as_the_company()
    {
        var prospect = new ProspectProfile();
        DiscoveryAgent.ExtractSignals(prospect, "We want a demo of AG ONE Safe");
        Assert.Null(prospect.Company);

        DiscoveryAgent.ExtractSignals(prospect, "We are Northwind Hiring");
        Assert.Equal("Northwind Hiring", prospect.Company);
    }

    [Fact]
    public async Task Salesforce_interest_without_a_pain_point_recommends_a_Salesforce_package_first()
    {
        var catalogue = CreateCatalogue();
        var picks = await catalogue.RecommendAsync(new ProspectProfile { Interest = VendorFocus.Salesforce });
        Assert.Equal("Salesforce", picks[0].Vendor);
    }

    [Fact]
    public async Task Planview_interest_without_a_pain_point_recommends_a_Planview_package_first()
    {
        var catalogue = CreateCatalogue();
        var picks = await catalogue.RecommendAsync(new ProspectProfile { Interest = VendorFocus.Planview });
        Assert.Equal("Planview", picks[0].Vendor);
    }

    [Fact]
    public async Task Security_need_still_recommends_AG_ONE_Safe()
    {
        var catalogue = CreateCatalogue();
        var picks = await catalogue.RecommendAsync(new ProspectProfile
        {
            Interest = VendorFocus.Unknown,
            PainPoint = "Need security and compliance"
        });
        Assert.Equal("agone-safe", picks[0].Id);
    }

    private static FileCatalogueService CreateCatalogue()
    {
        var data = FindDataRoot();
        var options = Options.Create(new SalesBasicOptions { DataPath = data });
        return new FileCatalogueService(options, NullLogger<FileCatalogueService>.Instance);
    }

    private static string FindDataRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "catalogues", "partner-catalogue.json");
            if (File.Exists(candidate))
            {
                return Path.Combine(dir.FullName, "data");
            }

            var nested = Path.Combine(dir.FullName, "SalesBasic", "data", "catalogues", "partner-catalogue.json");
            if (File.Exists(nested))
            {
                return Path.Combine(dir.FullName, "SalesBasic", "data");
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not find SalesBasic/data.");
    }
}
