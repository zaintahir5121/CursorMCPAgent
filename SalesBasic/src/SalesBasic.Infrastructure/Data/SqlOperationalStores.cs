using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;

namespace SalesBasic.Infrastructure.Data;

public sealed class SqlSessionStore(IServiceScopeFactory scopes, ILogger<SqlSessionStore> logger) : ISessionStore
{
    public async Task<ConversationSession> GetOrCreateAsync(string? sessionId, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            var existing = await FindAsync(sessionId, ct);
            if (existing is not null)
            {
                return existing;
            }
        }

        var session = new ConversationSession();
        await SaveAsync(session, ct);
        return session;
    }

    public async Task<ConversationSession?> FindAsync(string sessionId, CancellationToken ct = default)
    {
        using var hold = Open();
        var db = hold.Db;
        var row = await db.ChatSessions.AsNoTracking().FirstOrDefaultAsync(s => s.SessionId == sessionId, ct);
        return row is null ? null : SalesJson.Deserialize<ConversationSession>(row.Payload);
    }

    public async Task SaveAsync(ConversationSession session, CancellationToken ct = default)
    {
        using var hold = Open();
        var db = hold.Db;
        var row = await db.ChatSessions.FirstOrDefaultAsync(s => s.SessionId == session.SessionId, ct);
        var payload = SalesJson.Serialize(session);
        if (row is null)
        {
            db.ChatSessions.Add(new ChatSessionEntity
            {
                SessionId = session.SessionId,
                Payload = payload,
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }
        else
        {
            row.Payload = payload;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        logger.LogDebug("Saved chat session {SessionId} to SQL Server", session.SessionId);
    }

    public async Task<IReadOnlyList<ConversationSession>> ListAsync(int take = 50, CancellationToken ct = default)
    {
        using var hold = Open();
        var db = hold.Db;
        var rows = await db.ChatSessions.AsNoTracking().OrderByDescending(s => s.UpdatedAt).Take(take).ToListAsync(ct);
        return rows.Select(r => SalesJson.Deserialize<ConversationSession>(r.Payload)).Where(s => s is not null).Cast<ConversationSession>().ToList();
    }

    private DbHold Open() => DbHold.Open(scopes);
}

public sealed class DbHold : IDisposable
{
    private readonly IServiceScope _scope;
    public SalesDbContext Db { get; }
    private DbHold(IServiceScope scope, SalesDbContext db) { _scope = scope; Db = db; }
    public static DbHold Open(IServiceScopeFactory scopes)
    {
        var scope = scopes.CreateScope();
        return new DbHold(scope, scope.ServiceProvider.GetRequiredService<SalesDbContext>());
    }
    public void Dispose() => _scope.Dispose();
}

public sealed class SqlCustomerConnectionStore(IServiceScopeFactory scopes, ILogger<SqlCustomerConnectionStore> logger) : ICustomerConnectionStore
{
    public async Task SaveAsync(CustomerTenantConnection connection, CancellationToken ct = default)
    {
        connection.UpdatedAt = DateTimeOffset.UtcNow;
        using var hold = DbHold.Open(scopes);
        var db = hold.Db;
        var row = await db.TenantConnections.FirstOrDefaultAsync(c => c.ConnectionId == connection.ConnectionId, ct);
        var payload = SalesJson.Serialize(connection);
        if (row is null)
        {
            db.TenantConnections.Add(new TenantConnectionEntity
            {
                ConnectionId = connection.ConnectionId,
                Provider = connection.Provider.ToString(),
                CustomerKey = connection.CustomerKey,
                Payload = payload,
                UpdatedAt = connection.UpdatedAt
            });
        }
        else
        {
            row.Provider = connection.Provider.ToString();
            row.CustomerKey = connection.CustomerKey;
            row.Payload = payload;
            row.UpdatedAt = connection.UpdatedAt;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Saved {Provider} connection for {Customer} in SQL Server", connection.Provider, connection.CustomerKey);
    }

    public async Task<CustomerTenantConnection?> FindAsync(TenantProvider provider, string customerKey, CancellationToken ct = default)
    {
        var key = Normalize(customerKey);
        var all = await ListAsync(provider, ct);
        return all.FirstOrDefault(c => Normalize(c.CustomerKey) == key
                                       || Normalize(c.CustomerName) == key
                                       || (!string.IsNullOrWhiteSpace(c.LoginHint) && c.LoginHint.Contains(key, StringComparison.OrdinalIgnoreCase)));
    }

    public async Task<CustomerTenantConnection?> FindByIdAsync(string connectionId, CancellationToken ct = default)
    {
        using var hold = DbHold.Open(scopes);
        var db = hold.Db;
        var row = await db.TenantConnections.AsNoTracking().FirstOrDefaultAsync(c => c.ConnectionId == connectionId, ct);
        return row is null ? null : SalesJson.Deserialize<CustomerTenantConnection>(row.Payload);
    }

    public async Task<IReadOnlyList<CustomerTenantConnection>> ListAsync(TenantProvider? provider = null, CancellationToken ct = default)
    {
        using var hold = DbHold.Open(scopes);
        var db = hold.Db;
        var query = db.TenantConnections.AsNoTracking().AsQueryable();
        if (provider is { } p)
        {
            var name = p.ToString();
            query = query.Where(c => c.Provider == name);
        }

        var rows = await query.OrderByDescending(c => c.UpdatedAt).ToListAsync(ct);
        return rows.Select(r => SalesJson.Deserialize<CustomerTenantConnection>(r.Payload)).Where(c => c is not null).Cast<CustomerTenantConnection>().ToList();
    }

    public async Task<bool> DeleteAsync(string connectionId, CancellationToken ct = default)
    {
        using var hold = DbHold.Open(scopes);
        var db = hold.Db;
        var row = await db.TenantConnections.FirstOrDefaultAsync(c => c.ConnectionId == connectionId, ct);
        if (row is null)
        {
            return false;
        }

        db.TenantConnections.Remove(row);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string Normalize(string value) =>
        value.Trim().ToLowerInvariant().Replace(" ", "").Replace("https://", "").Replace("http://", "");
}
