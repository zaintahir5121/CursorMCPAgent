using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Models;
using SalesBasic.Core.Options;

namespace SalesBasic.Infrastructure.Persistence;

public sealed class FileSessionStore : ISessionStore
{
    private readonly ConcurrentDictionary<string, ConversationSession> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _root;
    private readonly ILogger<FileSessionStore> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public FileSessionStore(IOptions<SalesBasicOptions> options, ILogger<FileSessionStore> logger)
    {
        _logger = logger;
        _root = Path.GetFullPath(options.Value.SessionStorePath);
        Directory.CreateDirectory(_root);
    }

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

    public Task<ConversationSession?> FindAsync(string sessionId, CancellationToken ct = default)
    {
        if (_cache.TryGetValue(sessionId, out var cached))
        {
            return Task.FromResult<ConversationSession?>(cached);
        }

        var path = Path.Combine(_root, $"{sessionId}.json");
        if (!File.Exists(path))
        {
            return Task.FromResult<ConversationSession?>(null);
        }

        var session = JsonSerializer.Deserialize<ConversationSession>(File.ReadAllText(path), JsonOptions);
        if (session is not null)
        {
            _cache[session.SessionId] = session;
        }

        return Task.FromResult(session);
    }

    public async Task SaveAsync(ConversationSession session, CancellationToken ct = default)
    {
        session.UpdatedAt = DateTimeOffset.UtcNow;
        _cache[session.SessionId] = session;
        var path = Path.Combine(_root, $"{session.SessionId}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(session, JsonOptions), ct);
        _logger.LogDebug("Saved session {SessionId}", session.SessionId);
    }

    public Task<IReadOnlyList<ConversationSession>> ListAsync(int take = 50, CancellationToken ct = default)
    {
        var fromDisk = Directory.Exists(_root)
            ? Directory.EnumerateFiles(_root, "*.json")
                .Select(f => JsonSerializer.Deserialize<ConversationSession>(File.ReadAllText(f), JsonOptions))
                .Where(s => s is not null)
                .Select(s => s!)
            : [];

        var merged = _cache.Values
            .Concat(fromDisk)
            .GroupBy(s => s.SessionId)
            .Select(g => g.First())
            .OrderByDescending(s => s.UpdatedAt)
            .Take(take)
            .ToList();

        return Task.FromResult<IReadOnlyList<ConversationSession>>(merged);
    }
}
