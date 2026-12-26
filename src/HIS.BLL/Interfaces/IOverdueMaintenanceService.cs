namespace HIS.BLL.Interfaces;

public sealed record OverdueMaintenanceResult(
    int ExpiredExceptionsCount,
    int ClosedPeriodsCount,
    int FailedCount,
    bool LockAcquired);

public interface IOverdueMaintenanceService
{
    Task<OverdueMaintenanceResult> RunAsync(CancellationToken ct = default);
}
