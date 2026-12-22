using SalesBasic.Core.Abstractions;

namespace SalesBasic.Api.Streaming;

public sealed class ReplyStream : IReplyStream
{
    private Func<string, object, CancellationToken, Task>? _write;

    public bool IsOpen => _write is not null;

    public void Attach(Func<string, object, CancellationToken, Task> write) => _write = write;

    public Task WriteAsync(string eventName, object payload, CancellationToken ct = default) =>
        _write is null ? Task.CompletedTask : _write(eventName, payload, ct);
}
