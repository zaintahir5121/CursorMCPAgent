using SalesBasic.Core.Sales;
using Xunit;

namespace SalesBasic.Tests;

public sealed class SalesDiagramTests
{
    [Theory]
    [InlineData("What is AG ONE Safe?", "safe")]
    [InlineData("How does Planview work?", "planview")]
    [InlineData("How is plan view important for the company?", "planview")]
    [InlineData("plainview", "planview")]
    [InlineData("What is a Salesforce contact?", "salesforce")]
    [InlineData("Show me the AG ONE marketplace", "marketplace")]
    public void Picks_a_diagram_for_the_question(string message, string id)
    {
        var diagram = SalesDiagram.For(message, "knowledge");
        Assert.NotNull(diagram);
        Assert.Equal(id, diagram.Id);
        Assert.NotEmpty(diagram.Nodes);
    }

    [Fact]
    public void Skips_a_diagram_during_handoff()
    {
        Assert.Null(SalesDiagram.For("What is AG ONE Safe?", "handoff"));
    }
}
