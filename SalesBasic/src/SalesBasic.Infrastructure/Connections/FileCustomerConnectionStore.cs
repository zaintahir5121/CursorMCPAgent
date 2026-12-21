using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Connections;

public sealed class FileCustomerConnectionStore : ICustomerConnectionStore
{
    private readonly string _root;
    private readonly ILogger<FileCustomerConnectionStore> _logger;
    private readonly object _gate = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public FileCustomerConnectionStore(IOptions<SalesBasicOptions> options, ILogger<FileCustomerConnectionStore> logger)
    {
        _logger = logger;
        _root = Path.GetFullPath(options.Value.ConnectionsPath);
        Directory.CreateDirectory(_root);
    }

    public Task SaveAsync(CustomerTenantConnection connection, CancellationToken ct = default)
    {
        connection.UpdatedAt = DateTimeOffset.UtcNow;
        var path = PathFor(connection.ConnectionId);
        lock (_gate)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(connection, JsonOpts));
        }

        _logger.LogInformation("Saved {Provider} connection for customer={Customer}", connection.Provider, connection.CustomerKey);
        return Task.CompletedTask;
    }

    public Task<CustomerTenantConnection?> FindAsync(TenantProvider provider, string customerKey, CancellationToken ct = default)
    {
        var key = Normalize(customerKey);
        var hit = LoadAll()
            .Where(c => c.Provider == provider)
            .FirstOrDefault(c => Normalize(c.CustomerKey) == key
                                 || Normalize(c.CustomerName) == key
                                 || (!string.IsNullOrWhiteSpace(c.LoginHint) && c.LoginHint.Contains(key, StringComparison.OrdinalIgnoreCase)));
        return Task.FromResult(hit);
    }

    public Task<CustomerTenantConnection?> FindByIdAsync(string connectionId, CancellationToken ct = default)
    {
        var path = PathFor(connectionId);
        if (!File.Exists(path))
        {
            return Task.FromResult<CustomerTenantConnection?>(null);
        }

        var conn = JsonSerializer.Deserialize<CustomerTenantConnection>(File.ReadAllText(path), JsonOpts);
        return Task.FromResult(conn);
    }

    public Task<IReadOnlyList<CustomerTenantConnection>> ListAsync(TenantProvider? provider = null, CancellationToken ct = default)
    {
        IEnumerable<CustomerTenantConnection> all = LoadAll();
        if (provider is { } p)
        {
            all = all.Where(c => c.Provider == p);
        }

        return Task.FromResult<IReadOnlyList<CustomerTenantConnection>>(all.OrderByDescending(c => c.ConnectedAt).ToList());
    }

    public Task<bool> DeleteAsync(string connectionId, CancellationToken ct = default)
    {
        var path = PathFor(connectionId);
        if (!File.Exists(path))
        {
            return Task.FromResult(false);
        }

        File.Delete(path);
        return Task.FromResult(true);
    }

    private IEnumerable<CustomerTenantConnection> LoadAll()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        return Directory.EnumerateFiles(_root, "*.json")
            .Select(f =>
            {
                try
                {
                    return JsonSerializer.Deserialize<CustomerTenantConnection>(File.ReadAllText(f), JsonOpts);
                }
                catch
                {
                    return null;
                }
            })
            .Where(c => c is not null)
            .Cast<CustomerTenantConnection>();
    }

    private string PathFor(string connectionId) => Path.Combine(_root, $"{connectionId}.json");

    private static string Normalize(string value) =>
        value.Trim().ToLowerInvariant().Replace(" ", "").Replace("https://", "").Replace("http://", "");
}
