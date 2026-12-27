namespace HIS.WinForms.Infrastructure;

/// <summary>UI-thread only. Stop cancels reads and drains admitted operations,
/// including writes that deliberately do not use the read token.</summary>
internal sealed class PageLifetime
{
    private readonly CancellationTokenSource _reads = new();
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<object, CancellationTokenSource> _latest = [];
    private int _active;
    private bool _canceling;
    public bool IsStopping { get; private set; }
    public CancellationToken ReadToken { get; }

    public PageLifetime() => ReadToken = _reads.Token;

    public async Task RunAsync(Func<Task> operation)
    {
        if (IsStopping) return;
        _active++;
        try
        {
            await operation();
        }
        catch (OperationCanceledException) when (ReadToken.IsCancellationRequested) { }
        finally
        {
            _active--;
            CompleteIfIdle();
        }
    }

    // A new selection supersedes only the previous read from the same control.
    public Task RunLatestAsync(object source, Func<CancellationToken, Task> read) =>
        RunAsync(async () =>
        {
            using var next = CancellationTokenSource.CreateLinkedTokenSource(ReadToken);
            _latest.TryGetValue(source, out var previous);
            _latest[source] = next;
            try
            {
                previous?.Cancel();
                await read(next.Token);
            }
            catch (OperationCanceledException) when (next.IsCancellationRequested) { }
            finally
            {
                if (_latest.GetValueOrDefault(source) == next) _latest.Remove(source);
            }
        });

    public Task StopAsync()
    {
        if (!IsStopping)
        {
            IsStopping = true;
            _canceling = true;
            try { _reads.Cancel(); }
            catch (AggregateException ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
            _canceling = false;
            CompleteIfIdle();
        }
        return _drained.Task;
    }

    private void CompleteIfIdle()
    {
        if (!IsStopping || _canceling || _active != 0) return;
        _reads.Dispose();
        _drained.TrySetResult();
    }
}
