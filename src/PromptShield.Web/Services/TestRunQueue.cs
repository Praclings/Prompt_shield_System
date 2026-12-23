using System.Collections.Concurrent;
using System.Threading.Channels;

namespace PromptShield.Web.Services;

public interface ITestRunQueue
{
    ValueTask EnqueueAsync(int runId, CancellationToken cancellationToken = default);
    IAsyncEnumerable<int> ReadAllAsync(CancellationToken cancellationToken);
}

/// <summary>One in-memory queue and one worker: runs execute one at a time.</summary>
public class TestRunQueue : ITestRunQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>();

    public ValueTask EnqueueAsync(int runId, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(runId, cancellationToken);

    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public interface ITestRunCancellationRegistry
{
    CancellationToken Register(int runId);
    bool Cancel(int runId);
    void Release(int runId);
}

public class TestRunCancellationRegistry : ITestRunCancellationRegistry
{
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _sources = new();

    public CancellationToken Register(int runId)
    {
        var cts = new CancellationTokenSource();
        _sources[runId] = cts;
        return cts.Token;
    }

    public bool Cancel(int runId)
    {
        if (!_sources.TryGetValue(runId, out var cts))
        {
            return false;
        }

        if (cts.IsCancellationRequested)
        {
            return true;
        }

        cts.Cancel();
        return true;
    }

    public void Release(int runId)
    {
        if (_sources.TryRemove(runId, out var cts))
        {
            cts.Dispose();
        }
    }
}
