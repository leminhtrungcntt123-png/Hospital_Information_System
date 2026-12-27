using System.Reflection;
using System.Runtime.ExceptionServices;

namespace HIS.WinForms.Infrastructure;

/// <summary>
/// The page owns its DI scope. Older pages do not yet expose a PageLifetime, so
/// observe their BLL tasks without replacing the task or changing its result.
/// Resolution inside the BLL still uses the original scoped provider.
/// </summary>
internal sealed class PageServices(IServiceProvider provider) : IServiceProvider
{
    private readonly Dictionary<Type, object> _services = [];
    private readonly HashSet<Task> _pending = [];

    public object? GetService(Type serviceType)
    {
        if (!serviceType.IsInterface || serviceType.Assembly != typeof(HIS.BLL.Services.IDoctorService).Assembly)
            return provider.GetService(serviceType);

        if (_services.TryGetValue(serviceType, out var cached)) return cached;
        var service = provider.GetService(serviceType);
        if (service == null) return null;

        var proxy = (ServiceProxy)DispatchProxy.Create(serviceType, typeof(ServiceProxy));
        proxy.Initialize(service, Track);
        _services.Add(serviceType, proxy);
        return proxy;
    }

    private void Track(Task task)
    {
        lock (_pending)
        {
            _pending.RemoveWhere(t => t.IsCompleted);
            _pending.Add(task);
        }
    }

    public async Task DrainAsync()
    {
        while (true)
        {
            Task[] batch;
            lock (_pending)
            {
                if (_pending.Count == 0) return;
                batch = [.. _pending];
                _pending.Clear();
            }

            // Handlers own the errors. Give their continuations a turn to start
            // any follow-up reads before checking the outstanding calls again.
            await Task.WhenAll(batch).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing |
                ConfigureAwaitOptions.ContinueOnCapturedContext);
            await Task.Yield();
        }
    }

    public class ServiceProxy : DispatchProxy
    {
        private object _target = null!;
        private Action<Task> _track = null!;

        internal void Initialize(object target, Action<Task> track)
        {
            _target = target;
            _track = track;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            try
            {
                var result = targetMethod!.Invoke(_target, args);
                if (result is Task task && !task.IsCompleted) _track(task);
                return result;
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }
}
