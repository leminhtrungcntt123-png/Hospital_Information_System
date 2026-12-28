using HIS.BLL.Interfaces;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HIS.BLL.Services;

/// <summary>
/// Xử lý định kỳ các bản ghi quá hạn một cách an toàn, idempotent và có khóa chống chạy trùng:
/// 1. ScheduleExceptions (Pending) quá thời điểm bắt đầu ca trực thực tế -> Expired.
/// 2. SchedulingPeriods (Open) quá EndDate -> Closed.
/// Không tự động hủy DoctorSchedules.Bidding, không đóng InProgress hay nội trú.
/// </summary>
public class OverdueMaintenanceService : IOverdueMaintenanceService
{
    private const long AdvisoryLockKey = 88420195L;

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OverdueMaintenanceService> _logger;

    public OverdueMaintenanceService(
        AppDbContext context,
        TimeProvider timeProvider,
        ILogger<OverdueMaintenanceService> logger)
    {
        _context = context;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<OverdueMaintenanceResult> RunAsync(CancellationToken ct = default)
    {
        NpgsqlConnection? lockConnection = null;
        bool lockAcquired = false;

        try
        {
            if (_context.Database.IsNpgsql())
            {
                var connStr = _context.Database.GetConnectionString();
                if (!string.IsNullOrWhiteSpace(connStr))
                {
                    lockConnection = new NpgsqlConnection(connStr);
                    await lockConnection.OpenAsync(ct);

                    await using var lockCmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", lockConnection);
                    lockCmd.Parameters.AddWithValue("key", AdvisoryLockKey);
                    var res = await lockCmd.ExecuteScalarAsync(ct);
                    lockAcquired = res is true;

                    if (!lockAcquired)
                    {
                        _logger.LogInformation("OverdueMaintenanceService bỏ qua chu kỳ vì instance khác đang giữ advisory lock.");
                        return new OverdueMaintenanceResult(0, 0, 0, false);
                    }
                }
            }
            else
            {
                lockAcquired = true;
            }

            var nowLocal = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
            var todayLocal = DateOnly.FromDateTime(nowLocal);

            int expiredExceptions = 0;
            int closedPeriods = 0;
            int skipped = 0;
            int failed = 0;

            // 1. ScheduleExceptions: Pending có thời điểm bắt đầu ca đã qua -> Expired
            var pendingExceptionIds = await _context.ScheduleExceptions
                .AsNoTracking()
                .Where(e => e.Status == ScheduleExceptionStatus.Pending && e.Date <= todayLocal)
                .Select(e => e.Id)
                .ToListAsync(ct);

            foreach (var exId in pendingExceptionIds)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (await TryExpireScheduleExceptionAsync(exId, nowLocal, ct))
                        expiredExceptions++;
                    else
                        skipped++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    failed++;
                    _logger.LogError(ex, "Lỗi xử lý quá hạn ScheduleException #{ExceptionId}. Tiếp tục các bản ghi còn lại.", exId);
                }
            }

            // 2. SchedulingPeriods: Open có EndDate < todayLocal -> Closed
            var openPeriodIds = await _context.SchedulingPeriods
                .AsNoTracking()
                .Where(p => p.Status == SchedulingPeriodStatus.Open && p.EndDate < todayLocal)
                .Select(p => p.Id)
                .ToListAsync(ct);

            foreach (var periodId in openPeriodIds)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (await TryCloseSchedulingPeriodAsync(periodId, nowLocal, ct))
                        closedPeriods++;
                    else
                        skipped++;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    failed++;
                    _logger.LogError(ex, "Lỗi đóng kỳ quá hạn SchedulingPeriod #{PeriodId}. Tiếp tục các bản ghi còn lại.", periodId);
                }
            }

            if (expiredExceptions > 0 || closedPeriods > 0 || skipped > 0 || failed > 0)
            {
                _logger.LogInformation(
                    "OverdueMaintenanceService chu kỳ hoàn tất: Expired={Expired}, Closed={Closed}, Skipped={Skipped}, Failed={Failed}.",
                    expiredExceptions, closedPeriods, skipped, failed);
            }

            return new OverdueMaintenanceResult(expiredExceptions, closedPeriods, failed, true);
        }
        finally
        {
            if (lockConnection != null)
            {
                if (lockAcquired)
                {
                    try
                    {
                        await using var unlockCmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", lockConnection);
                        unlockCmd.Parameters.AddWithValue("key", AdvisoryLockKey);
                        await unlockCmd.ExecuteScalarAsync(CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Không thể giải phóng PostgreSQL advisory lock.");
                    }
                }
                await lockConnection.DisposeAsync();
            }
        }
    }

    private Task<bool> TryExpireScheduleExceptionAsync(int exceptionId, DateTime nowLocal, CancellationToken ct)
    {
        return _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            try
            {
                var ex = await _context.ScheduleExceptions
                    .Include(e => e.Schedule)
                    .FirstOrDefaultAsync(e => e.Id == exceptionId, ct);

                if (ex == null || ex.Status != ScheduleExceptionStatus.Pending)
                    return false;

                TimeOnly? shiftStart = ex.Schedule?.StartTime;
                if (!shiftStart.HasValue && ex.Shift.HasValue)
                {
                    shiftStart = await _context.DoctorSchedules
                        .AsNoTracking()
                        .Where(s => s.DoctorId == ex.DoctorId
                                 && s.WorkDate == ex.Date
                                 && s.Shift == ex.Shift.Value
                                 && s.Status != DoctorScheduleStatus.Cancelled
                                 && s.Status != DoctorScheduleStatus.Rejected)
                        .Select(s => (TimeOnly?)s.StartTime)
                        .FirstOrDefaultAsync(ct);
                }

                if (!shiftStart.HasValue)
                {
                    _logger.LogWarning(
                        "ScheduleException #{ExceptionId} (DoctorId={DoctorId}, Date={Date}, Shift={Shift}) không tìm thấy DoctorSchedule tương ứng — bỏ qua không tự đoán giờ.",
                        ex.Id, ex.DoctorId, ex.Date, ex.Shift);
                    return false;
                }

                var startDateTime = ex.Date.ToDateTime(shiftStart.Value);
                if (startDateTime > nowLocal)
                    return false;

                ex.Status = ScheduleExceptionStatus.Expired;

                _context.AccessLogs.Add(new AccessLog
                {
                    AccountId = null,
                    Action = "AUTO_EXPIRE",
                    EntityName = nameof(ScheduleException),
                    EntityId = ex.Id,
                    IsSuccess = true,
                    Severity = "INFO",
                    OccurredAt = nowLocal,
                    Details = $"Pending -> Expired | Nguồn: BackgroundWorker | Quá thời điểm bắt đầu ca ({ex.Date:dd/MM/yyyy} {shiftStart.Value:HH:mm})"
                });

                await _context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return true;
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw;
            }
        });
    }

    private Task<bool> TryCloseSchedulingPeriodAsync(int periodId, DateTime nowLocal, CancellationToken ct)
    {
        return _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            try
            {
                var period = await _context.SchedulingPeriods
                    .FirstOrDefaultAsync(p => p.Id == periodId, ct);

                var todayLocal = DateOnly.FromDateTime(nowLocal);
                if (period == null || period.Status != SchedulingPeriodStatus.Open || period.EndDate >= todayLocal)
                    return false;

                period.Status = SchedulingPeriodStatus.Closed;

                _context.AccessLogs.Add(new AccessLog
                {
                    AccountId = null,
                    Action = "AUTO_EXPIRE",
                    EntityName = nameof(SchedulingPeriod),
                    EntityId = period.Id,
                    IsSuccess = true,
                    Severity = "INFO",
                    OccurredAt = nowLocal,
                    Details = $"Open -> Closed | Nguồn: BackgroundWorker | Quá ngày kết thúc kỳ ({period.EndDate:dd/MM/yyyy})"
                });

                await _context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return true;
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw;
            }
        });
    }
}
