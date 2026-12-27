using HIS.WinForms.Controls;
using Xunit;

namespace HIS.Tests.Unit;

public class UiDbGateTests
{
    [Fact]
    public async Task BusyGate_RejectsDuplicateAndSerializesReads()
    {
        var gate = new UiDbGate();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = gate.RunAsync(() => release.Task);
        Assert.True(gate.IsBusy);
        Assert.False(await gate.TryRunAsync(() => throw new InvalidOperationException()));
        bool entered = false;
        var second = gate.RunAsync(() => { entered = true; return Task.CompletedTask; });
        Assert.False(entered);
        release.SetResult();
        await Task.WhenAll(first, second);
        Assert.True(entered);
        Assert.False(gate.IsBusy);
    }

    [Fact]
    public async Task ChildEvent_CannotBypassGateThroughExecutionContext()
    {
        var gate = new UiDbGate();
        await gate.RunAsync(async () =>
        {
            Assert.False(await gate.TryRunAsync(() => Task.CompletedTask));
        });
    }

    [Fact]
    public async Task CancelQueuedWork_DoesNotReleaseActiveOwner()
    {
        var gate = new UiDbGate();
        using var cts = new CancellationTokenSource();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = gate.RunAsync(() => release.Task);
        var waiting = gate.RunAsync(() => throw new InvalidOperationException(), cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.True(gate.IsBusy);
        release.SetResult();
        await first;
        Assert.False(gate.IsBusy);
    }

    [Fact]
    public async Task Failure_ReleasesGate()
    {
        var gate = new UiDbGate();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gate.TryRunAsync(() => throw new InvalidOperationException()));
        Assert.True(await gate.TryRunAsync(() => Task.CompletedTask));
    }
}
