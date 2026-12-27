using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Infrastructure;

internal sealed class UiOperationRunner(IServiceScopeFactory scopes) : IUiOperationRunner
{
    public async Task RunAsync(Func<IServiceProvider, Task> operation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var scope = scopes.CreateAsyncScope();
        await operation(scope.ServiceProvider);
    }
}
