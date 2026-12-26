using HIS.BLL.Interfaces;

namespace HIS.Web.Workers;

/// <summary>
/// BackgroundService chạy định kỳ mỗi 5 phút để xử lý các đơn/kỳ quá hạn qua IOverdueMaintenanceService.
/// Chống overlap trong cùng process bằng SemaphoreSlim(1,1) và hỗ trợ nhiều instance qua PostgreSQL Advisory Lock.
/// </summary>
public sealed class OverdueMaintenanceWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<OverdueMaintenanceWorker> logger) : BackgroundService
{
    private readonly SemaphoreSlim _runGate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));

        while (!stoppingToken.IsCancellationRequested)
        {
            if (await _runGate.WaitAsync(0, stoppingToken))
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var maintenance = scope.ServiceProvider.GetRequiredService<IOverdueMaintenanceService>();
                    var result = await maintenance.RunAsync(stoppingToken);
                    if (result.ExpiredExceptionsCount > 0 || result.ClosedPeriodsCount > 0 || result.FailedCount > 0)
                    {
                        logger.LogInformation(
                            "OverdueMaintenanceWorker hoàn tất: ExpiredExceptions={Expired}, ClosedPeriods={Closed}, Failed={Failed}.",
                            result.ExpiredExceptionsCount, result.ClosedPeriodsCount, result.FailedCount);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lỗi chu kỳ OverdueMaintenanceWorker; sẽ thử lại ở chu kỳ kế tiếp.");
                }
                finally
                {
                    _runGate.Release();
                }
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
