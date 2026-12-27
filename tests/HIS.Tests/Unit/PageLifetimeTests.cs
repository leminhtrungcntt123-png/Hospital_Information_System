using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class PageLifetimeTests
{
    [Fact]
    public async Task Stop_CancelsReadsAndWaitsForWrites()
    {
        var lifetime = new PageLifetime();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var write = lifetime.RunAsync(() => release.Task);
        var read = lifetime.RunAsync(() => Task.Delay(Timeout.Infinite, lifetime.ReadToken));
        var drain = lifetime.StopAsync();
        Assert.True(lifetime.ReadToken.IsCancellationRequested);
        Assert.False(drain.IsCompleted);
        Assert.Same(drain, lifetime.StopAsync());
        await lifetime.RunAsync(() => throw new InvalidOperationException());
        release.SetResult();
        await Task.WhenAll(read, write, drain).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task FailedOperation_DoesNotBlockShutdown()
    {
        var lifetime = new PageLifetime();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            lifetime.RunAsync(() => throw new InvalidOperationException()));
        Assert.True(lifetime.StopAsync().IsCompletedSuccessfully);
    }

    [Fact]
    public async Task LegacyPage_DrainsOutstandingServiceCallsAndPreservesResult()
    {
        var pending = new TaskCompletionSource<IReadOnlyList<DoctorListItemDto>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var doctors = new Mock<IDoctorService>();
        doctors.Setup(x => x.GetDoctorsAsync(default)).Returns(pending.Task);
        using var root = new ServiceCollection().AddScoped(_ => doctors.Object).BuildServiceProvider();
        using var scope = root.CreateScope();
        var services = new PageServices(scope.ServiceProvider);
        var service = services.GetRequiredService<IDoctorService>();
        var result = service.GetDoctorsAsync();
        Assert.Same(pending.Task, result);
        var drain = services.DrainAsync();
        Assert.False(drain.IsCompleted);
        pending.SetResult([]);
        await drain.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(await result);
    }
}
