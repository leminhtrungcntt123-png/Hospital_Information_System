namespace HIS.WinForms.Controls;

/// <summary>Enter only at event boundaries. Nested work calls core methods directly.</summary>
public sealed class UiDbGate
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    public bool IsBusy => _gate.CurrentCount == 0;

    public async Task RunAsync(Func<Task> action, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        await ExecuteAsync(action, ct);
    }

    public async Task<bool> TryRunAsync(Func<Task> action, CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct)) return false;
        await ExecuteAsync(action, ct);
        return true;
    }

    private async Task ExecuteAsync(Func<Task> action, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            await action();
        }
        finally
        {
            _gate.Release();
        }
    }
}
