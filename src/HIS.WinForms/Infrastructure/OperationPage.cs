using System.Diagnostics.CodeAnalysis;
using HIS.WinForms.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Infrastructure;

/// <summary>One gate per page, one DI scope per admitted handler. All entry points run on the UI thread.</summary>
public class OperationPage : UserControl
{
    private readonly UiDbGate _gate = new();
    private IServiceProvider? _services;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal IUiOperationRunner? Runner { get; set; }
    internal PageLifetime Lifetime { get; } = new();
    protected CancellationToken ReadToken { get; private set; }

    public OperationPage()
    {
        Disposed += (_, _) => { _ = Lifetime.StopAsync(); };
    }

    // Directly constructed controls can still use the supplied services (Designer/tests).
    [return: NotNullIfNotNull(nameof(supplied))]
    protected T? Service<T>(T? supplied) where T : class =>
        _services == null || supplied == null ? supplied : _services.GetRequiredService<T>();

    // Also check after awaits: some services complete even after cancellation.
    // Writes do not receive a cancellation token; only their late UI updates are discarded.
    protected async Task<T> CurrentAsync<T>(Task<T> task)
    {
        var result = await task;
        ReadToken.ThrowIfCancellationRequested();
        return result;
    }

    protected Task RunPageAsync(Func<Task> action, Label status) =>
        Lifetime.RunAsync(() => ExecuteAsync(action, status, Lifetime.ReadToken, false));

    protected Task SelectLatestAsync(Control source, Func<Task> action, Label status, bool lockPage = false) =>
        Lifetime.RunLatestAsync(source, token => ExecuteAsync(action, status, token, true, lockPage));

    private async Task ExecuteAsync(Func<Task> action, Label status, CancellationToken token, bool selection, bool lockPage = true)
    {
        async Task InvokeAsync()
        {
            token.ThrowIfCancellationRequested();
            ReadToken = token;
            bool restore = lockPage && Enabled;
            try
            {
                if (restore) Enabled = false;
                if (Runner == null) await action();
                else await Runner.RunAsync(sp =>
                {
                    _services = sp;
                    return action();
                }, token);
            }
            finally
            {
                _services = null;
                if (restore && !Lifetime.IsStopping && !IsDisposed && !Disposing) Enabled = true;
            }
        }

        try
        {
            if (selection) await _gate.RunAsync(InvokeAsync, token);
            else if (!await _gate.TryRunAsync(InvokeAsync, token) && !token.IsCancellationRequested)
                status.Text = "Đang tải dữ liệu. Vui lòng chờ trước khi thao tác.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError($"{GetType().Name}/{action.Method.Name}: {ex.GetType().Name}");
            if (!token.IsCancellationRequested && !IsDisposed && !Disposing)
                status.Text = "Không thể hoàn tất thao tác. Vui lòng tải lại dữ liệu trước khi thử lại.";
        }
    }
}
