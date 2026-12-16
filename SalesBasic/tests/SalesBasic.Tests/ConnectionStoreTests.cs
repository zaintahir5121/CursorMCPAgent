using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;
using SalesBasic.Infrastructure.Connections;
using Xunit;

namespace SalesBasic.Tests;

public class ConnectionStoreTests
{
    [Fact]
    public async Task Delete_removes_the_org_from_the_integration_list()
    {
        var root = Path.Combine(Path.GetTempPath(), "salesbasic-conn-tests", Guid.NewGuid().ToString("N"));
        var store = new FileCustomerConnectionStore(
            Options.Create(new SalesBasicOptions { ConnectionsPath = root }),
            NullLogger<FileCustomerConnectionStore>.Instance);
        var conn = new CustomerTenantConnection
        {
            Provider = TenantProvider.Planview,
            CustomerKey = "northwind.example",
            CustomerName = "Northwind"
        };

        await store.SaveAsync(conn);
        Assert.Single(await store.ListAsync());

        Assert.True(await store.DeleteAsync(conn.ConnectionId));
        Assert.Empty(await store.ListAsync());
        Assert.False(await store.DeleteAsync(conn.ConnectionId));
    }
}
