using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Data;

public sealed class SqlBuyerMemoryStore(IServiceScopeFactory scopes, ILogger<SqlBuyerMemoryStore> logger) : IBuyerMemoryStore
{
    public async Task<BuyerMemory?> FindAsync(string memoryKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(memoryKey))
        {
            return null;
        }

        using var hold = DbHold.Open(scopes);
        var row = await hold.Db.BuyerMemories.AsNoTracking().FirstOrDefaultAsync(item => item.MemoryKey == memoryKey, ct);
        return row is null ? null : SalesJson.Deserialize<BuyerMemory>(row.Payload);
    }

    public async Task SaveAsync(BuyerMemory memory, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(memory.MemoryKey))
        {
            return;
        }

        memory.UpdatedAt = DateTimeOffset.UtcNow;
        using var hold = DbHold.Open(scopes);
        var row = await hold.Db.BuyerMemories.FirstOrDefaultAsync(item => item.MemoryKey == memory.MemoryKey, ct);
        var payload = SalesJson.Serialize(memory);
        if (row is null)
        {
            hold.Db.BuyerMemories.Add(new BuyerMemoryEntity
            {
                MemoryKey = memory.MemoryKey,
                Payload = payload,
                UpdatedAt = memory.UpdatedAt
            });
        }
        else
        {
            row.Payload = payload;
            row.UpdatedAt = memory.UpdatedAt;
        }

        await hold.Db.SaveChangesAsync(ct);
        logger.LogDebug("Saved buyer memory {MemoryKey}", memory.MemoryKey);
    }
}

public sealed class FileBuyerMemoryStore : IBuyerMemoryStore
{
    private readonly string _root;
    private readonly ILogger<FileBuyerMemoryStore> _logger;

    public FileBuyerMemoryStore(IOptions<SalesBasicOptions> options, ILogger<FileBuyerMemoryStore> logger)
    {
        _logger = logger;
        var sessions = Path.GetFullPath(options.Value.SessionStorePath);
        _root = Path.Combine(Path.GetDirectoryName(sessions) ?? sessions, "memory");
        Directory.CreateDirectory(_root);
    }

    public async Task<BuyerMemory?> FindAsync(string memoryKey, CancellationToken ct = default)
    {
        var path = PathFor(memoryKey);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<BuyerMemory>(stream, SalesJson.Options, ct);
    }

    public async Task SaveAsync(BuyerMemory memory, CancellationToken ct = default)
    {
        memory.UpdatedAt = DateTimeOffset.UtcNow;
        var path = PathFor(memory.MemoryKey);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, memory, SalesJson.Options, ct);
        _logger.LogDebug("Saved buyer memory {MemoryKey}", memory.MemoryKey);
    }

    private string PathFor(string memoryKey)
    {
        var safe = string.Concat((memoryKey ?? "unknown").Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_'));
        return Path.Combine(_root, safe + ".json");
    }
}
