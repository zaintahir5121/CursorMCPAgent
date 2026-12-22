using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class ProductNamesTests
{
    [Theory]
    [InlineData("plan view", "planview")]
    [InlineData("plainview", "planview")]
    [InlineData("plain view", "planview")]
    [InlineData("sales force", "salesforce")]
    [InlineData("market place", "marketplace")]
    [InlineData("ag-one safe", "ag one safe")]
    public void Canonical_reads_the_spoken_product_name(string spoken, string expected)
    {
        Assert.Contains(expected, ProductNames.Canonical(spoken), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Search_text_adds_planview_for_a_spaced_name()
    {
        var search = ConversationLanguage.SearchText("how is plan view important");
        Assert.Contains("planview", search, StringComparison.OrdinalIgnoreCase);
    }
}
