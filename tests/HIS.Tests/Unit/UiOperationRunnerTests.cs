using HIS.WinForms.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HIS.Tests.Unit;

public class UiOperationRunnerTests
{
    private sealed class ScopedProbe : IAsyncDisposable
    {
        public bool Disposed { get; private set; }
        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            Disposed = true;
        }
    }

    private static ServiceProvider BuildProvider() => new ServiceCollection()
        .AddScoped(_ => new ScopedProbe())
        .AddSingleton<IUiOperationRunner, UiOperationRunner>()
        .BuildServiceProvider(validateScopes: true);

    [Fact]
    public async Task OverlappingOperations_KeepIndependentScopesUntilEachFinishes()
    {
        await using var provider = BuildProvider();
        var runner = provider.GetRequiredService<IUiOperationRunner>();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ScopedProbe? first = null, second = null;
        var active = runner.RunAsync(async sp =>
        {
            first = sp.GetRequiredService<ScopedProbe>();
            await finish.Task;
            Assert.Same(first, sp.GetRequiredService<ScopedProbe>());
        });
        await runner.RunAsync(sp =>
        {
            second = sp.GetRequiredService<ScopedProbe>();
            return Task.CompletedTask;
        });
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.True(second.Disposed);
        Assert.False(first.Disposed);
        finish.SetResult();
        await active;
        Assert.True(first.Disposed);
    }

    [Fact]
    public async Task FailedOperation_AwaitsAsyncDisposalAndPreservesError()
    {
        await using var provider = BuildProvider();
        var runner = provider.GetRequiredService<IUiOperationRunner>();
        ScopedProbe? probe = null;
        var failure = new InvalidOperationException();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(sp =>
        {
            probe = sp.GetRequiredService<ScopedProbe>();
            throw failure;
        }));
        Assert.Same(failure, error);
        Assert.True(probe?.Disposed);
    }

    [Fact]
    public async Task CanceledBeforeEntry_NeverInvokesAction()
    {
        await using var provider = BuildProvider();
        var runner = provider.GetRequiredService<IUiOperationRunner>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync(_ => throw new InvalidOperationException(), new CancellationToken(true)));
    }

    [Fact]
    public async Task ClosingPage_DrainsWriteBeforeReleasingScope()
    {
        await using var provider = BuildProvider();
        var runner = provider.GetRequiredService<IUiOperationRunner>();
        var lifetime = new PageLifetime();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ScopedProbe? probe = null;
        var write = lifetime.RunAsync(() => runner.RunAsync(sp =>
        {
            probe = sp.GetRequiredService<ScopedProbe>();
            return finish.Task;
        }, lifetime.ReadToken));
        var stopping = lifetime.StopAsync();
        Assert.False(stopping.IsCompleted);
        Assert.False(probe?.Disposed);
        finish.SetResult();
        await Task.WhenAll(stopping, write).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(probe?.Disposed);
    }

    [Fact]
    public async Task NewSelection_CancelsOnlyTheSupersededRead()
    {
        var lifetime = new PageLifetime();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var grid = new object();
        var rendered = new List<int>();
        Task Select(int id) => lifetime.RunLatestAsync(grid, async ct =>
        {
            if (id == 1) await release.Task;
            ct.ThrowIfCancellationRequested();
            rendered.Add(id);
        });
        var first = Select(1);
        var independent = lifetime.RunLatestAsync(new object(), async ct =>
        {
            await release.Task;
            Assert.False(ct.IsCancellationRequested);
        });
        await Select(2);
        release.SetResult();
        await Task.WhenAll(first, independent);
        Assert.Equal(new[] { 2 }, rendered);
        await lifetime.StopAsync();
    }
}
