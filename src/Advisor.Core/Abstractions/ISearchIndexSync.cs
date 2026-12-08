namespace Advisor.Core.Abstractions;

public interface ISearchIndexSync
{
    bool IsConfigured { get; }
    Task<int> SyncAsync(CancellationToken ct = default);
}
