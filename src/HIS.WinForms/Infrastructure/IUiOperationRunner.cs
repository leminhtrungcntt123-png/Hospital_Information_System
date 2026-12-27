namespace HIS.WinForms.Infrastructure;

internal interface IUiOperationRunner
{
    Task RunAsync(Func<IServiceProvider, Task> operation, CancellationToken cancellationToken = default);
}
