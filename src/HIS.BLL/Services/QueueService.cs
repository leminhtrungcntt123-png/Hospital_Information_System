using HIS.BLL.Common;
using HIS.BLL.Interfaces;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace HIS.BLL.Services;

public class QueueService : IQueueService
{
    // Số ứng viên tối đa thử lần lượt khi ca đầu hàng đã bị bác sĩ khác gọi cùng lúc
    private const int MaxCandidates = 10;

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly ISystemConfigurationService? _configService;

    public QueueService(
        AppDbContext context,
        TimeProvider timeProvider,
        ISystemConfigurationService? configService = null)
    {
        _context = context;
        _timeProvider = timeProvider;
        _configService = configService;
    }

    public async Task<Result<int>> CallNextPatientAsync(int roomId, int doctorAccountId, CancellationToken ct = default)
    {
        var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == doctorAccountId, ct);
        var deptHead = await _context.DepartmentHeads.AsNoTracking().FirstOrDefaultAsync(dh => dh.AccountId == doctorAccountId, ct);

        int? departmentId = deptHead?.DepartmentId ?? doctor?.DepartmentId;

        var todayStart = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime).ToDateTime(TimeOnly.MinValue);
        var todayEnd = todayStart.AddDays(1);

        // Truy vấn chọn ứng viên: không tracking để lần đọc lại sau khi lấy khóa luôn lấy dữ liệu mới từ DB.
        // Chỉ lấy lượt khám của HÔM NAY để không gọi nhầm ca tồn từ ngày trước.
        var query = _context.Appointments
            .AsNoTracking()
            .Where(a => (a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && a.VitalSigns != null)
                        || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3))
            .Where(a => (a.Slot != null && a.Slot.StartTime >= todayStart && a.Slot.StartTime < todayEnd)
                        || (a.Slot == null && a.CreatedAt >= todayStart && a.CreatedAt < todayEnd));

        if (doctor != null)
        {
            query = query.Where(a => a.DoctorId == doctor.Id);
            if (roomId > 0)
            {
                query = query.Where(a => a.RoomId == roomId);
            }
        }
        else if (departmentId.HasValue && departmentId.Value > 0)
        {
            query = query.Where(a => a.DepartmentId == departmentId.Value || (a.Doctor != null && a.Doctor.DepartmentId == departmentId.Value));
        }
        else if (roomId > 0)
        {
            query = query.Where(a => a.RoomId == roomId);
        }

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // Mỗi lần thử lại (lỗi tạm thời) bắt đầu với ChangeTracker sạch để không ghi lịch sử hai lần
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);

            // Ưu tiên giảm dần (3 = khẩn cấp nhất), cùng mức ưu tiên thì ai đến trước được gọi trước.
            var candidateIds = await query
                .OrderByDescending(a => a.PriorityLevel)
                .ThenBy(a => a.CheckedInAt ?? a.CreatedAt)
                .ThenBy(a => a.Id)
                .Select(a => a.Id)
                .Take(MaxCandidates)
                .ToListAsync(ct);

            if (candidateIds.Count == 0)
            {
                return Result.Failure<int>("NO_PATIENT", "Hiện không có bệnh nhân nào đủ điều kiện sinh hiệu đang chờ gọi vào phòng khám.");
            }

            foreach (var candidateId in candidateIds)
            {
                if (_context.Database.IsNpgsql())
                {
                    await _context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock({candidateId})", ct);
                }

                // Đọc lại SAU khi có khóa (có tracking) để kiểm tra trạng thái mới nhất.
                var lockedApp = await _context.Appointments
                    .Include(a => a.VitalSigns)
                    .SingleOrDefaultAsync(a => a.Id == candidateId, ct);

                bool isEmergencyBypass = lockedApp != null
                    && lockedApp.StatusId == (int)AppointmentStatusId.CheckedIn
                    && lockedApp.PriorityLevel >= 3;

                if (lockedApp == null ||
                    (!isEmergencyBypass && (lockedApp.StatusId != (int)AppointmentStatusId.ReadyForDoctor || lockedApp.VitalSigns == null)))
                {
                    // Ca này vừa được bác sĩ khác gọi: thử ca kế tiếp trong hàng
                    continue;
                }

                var now = _timeProvider.GetLocalNow().DateTime;
                int oldStatusId = lockedApp.StatusId;
                lockedApp.StatusId = (int)AppointmentStatusId.InProgress;
                lockedApp.CalledAt = now;
                lockedApp.UpdatedAt = now;

                _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
                {
                    AppointmentId = lockedApp.Id,
                    OldStatusId = oldStatusId,
                    NewStatusId = (int)AppointmentStatusId.InProgress,
                    PerformedBy = doctorAccountId,
                    ChangedAt = now
                });

                await _context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                int displayNum = lockedApp.Id;
                if (!string.IsNullOrWhiteSpace(lockedApp.QueueNumber))
                {
                    var digits = new string(lockedApp.QueueNumber.Where(char.IsDigit).ToArray());
                    if (int.TryParse(digits, out var parsed)) displayNum = parsed;
                }

                return Result<int>.Success(displayNum);
            }

            return Result.Failure<int>("INVALID_STATE", "Các lượt khám đầu hàng vừa được gọi bởi yêu cầu khác. Vui lòng thử lại.");
        });
    }

    public async Task<Result> SkipAsync(int appointmentId, int actorAccountId, string? reason = null, CancellationToken ct = default)
    {
        if (appointmentId <= 0 || actorAccountId <= 0)
            return Result.Failure("VALIDATION", "Thông tin lượt khám hoặc nhân viên không hợp lệ.");

        bool isStaff = await _context.Accounts
            .AsNoTracking()
            .AnyAsync(a => a.Id == actorAccountId && a.IsActive
                        && a.RoleId != (int)RoleId.Patient, ct);
        if (!isStaff)
            return Result.Failure("FORBIDDEN", "Bạn không có quyền xác nhận bỏ qua lượt.");

        int waitMinutes = _configService != null
            ? await _configService.GetIntAsync("QUEUE_SKIP_WAIT_MINUTES", 0, ct)
            : 0;

        var nowLocal = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);

        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            Appointment? app = _context.Database.IsNpgsql()
                ? await _context.Appointments
                    .FromSqlInterpolated($"SELECT * FROM appointments WHERE id = {appointmentId} FOR UPDATE")
                    .FirstOrDefaultAsync(ct)
                : await _context.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct);

            if (app == null)
                return Result.Failure("NOT_FOUND", "Không tìm thấy lượt khám.");

            var currentStatus = (AppointmentStatusId)app.StatusId;
            if (!AppointmentStateMachine.CanTransition(currentStatus, AppointmentStatusId.Skipped))
                return Result.Failure("INVALID_STATE", $"Không thể bỏ qua lượt ở trạng thái '{currentStatus}'.");

            if (waitMinutes > 0)
            {
                if (!app.CalledAt.HasValue || (nowLocal - app.CalledAt.Value).TotalMinutes < waitMinutes)
                    return Result.Failure("WAIT_REQUIRED", $"Cần chờ tối thiểu {waitMinutes} phút sau khi gọi số mới được phép bỏ qua lượt.");
            }

            int oldStatusId = app.StatusId;
            app.StatusId = (int)AppointmentStatusId.Skipped;
            app.UpdatedAt = nowLocal;

            _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
            {
                AppointmentId = app.Id,
                OldStatusId = oldStatusId,
                NewStatusId = (int)AppointmentStatusId.Skipped,
                PerformedBy = actorAccountId,
                ChangedAt = nowLocal
            });

            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = app.PatientId,
                Action = "SKIP_QUEUE",
                EntityName = nameof(Appointment),
                EntityId = app.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = nowLocal,
                Details = $"Số {app.QueueNumber ?? "—"}: {currentStatus} -> Skipped | Lý do: {(string.IsNullOrWhiteSpace(reason) ? "Vắng mặt khi gọi số" : reason.Trim())}"
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success();
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<Result<string>> RequeueSkippedAsync(int appointmentId, int actorAccountId, CancellationToken ct = default)
    {
        if (appointmentId <= 0 || actorAccountId <= 0)
            return Result.Failure<string>("VALIDATION", "Thông tin lượt khám hoặc nhân viên không hợp lệ.");

        bool isStaff = await _context.Accounts
            .AsNoTracking()
            .AnyAsync(a => a.Id == actorAccountId && a.IsActive
                        && a.RoleId != (int)RoleId.Patient, ct);
        if (!isStaff)
            return Result.Failure<string>("FORBIDDEN", "Bạn không có quyền cấp lại số thứ tự.");

        var nowLocal = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        var today = DateOnly.FromDateTime(nowLocal);

        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            Appointment? app = _context.Database.IsNpgsql()
                ? await _context.Appointments
                    .FromSqlInterpolated($"SELECT * FROM appointments WHERE id = {appointmentId} FOR UPDATE")
                    .Include(a => a.Slot)
                    .FirstOrDefaultAsync(ct)
                : await _context.Appointments
                    .Include(a => a.Slot)
                    .FirstOrDefaultAsync(a => a.Id == appointmentId, ct);

            if (app == null)
                return Result.Failure<string>("NOT_FOUND", "Không tìm thấy lượt khám.");

            if (app.StatusId != (int)AppointmentStatusId.Skipped)
                return Result.Failure<string>("CONCURRENCY", "Lượt khám không còn ở trạng thái Bỏ qua (có thể đã được nhân viên khác cấp lại số).");

            int roomId = app.RoomId ?? 0;
            if (roomId <= 0)
                return Result.Failure<string>("INVALID_STATE", "Lượt khám chưa gắn phòng khám để cấp lại số thứ tự.");

            var shift = app.Slot != null
                ? (app.Slot.StartTime.Hour < 12 ? ExamShift.Morning : ExamShift.Afternoon)
                : (nowLocal.Hour < 12 ? ExamShift.Morning : ExamShift.Afternoon);

            var channel = app.BookingChannel;
            int nextNumber;

            if (_context.Database.IsNpgsql())
            {
                string shiftStr = shift == ExamShift.Morning ? "MORNING" : "AFTERNOON";
                string channelStr = channel == BookingChannel.Web ? "WEB" : "ON_SITE";

                var conn = _context.Database.GetDbConnection();
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = _context.Database.CurrentTransaction?.GetDbTransaction();
                cmd.CommandText = @"
                    INSERT INTO queue_counters (queue_date, room_id, shift, channel, last_number)
                    VALUES (@qdate, @rid, @shift, @chan, 1)
                    ON CONFLICT (queue_date, room_id, shift, channel)
                    DO UPDATE SET last_number = queue_counters.last_number + 1
                    RETURNING last_number;";

                var pDate = cmd.CreateParameter(); pDate.ParameterName = "qdate"; pDate.Value = today.ToDateTime(TimeOnly.MinValue); cmd.Parameters.Add(pDate);
                var pRoom = cmd.CreateParameter(); pRoom.ParameterName = "rid"; pRoom.Value = roomId; cmd.Parameters.Add(pRoom);
                var pShift = cmd.CreateParameter(); pShift.ParameterName = "shift"; pShift.Value = shiftStr; cmd.Parameters.Add(pShift);
                var pChan = cmd.CreateParameter(); pChan.ParameterName = "chan"; pChan.Value = channelStr; cmd.Parameters.Add(pChan);

                var scalar = await cmd.ExecuteScalarAsync(ct);
                nextNumber = Convert.ToInt32(scalar);
            }
            else
            {
                var counter = await _context.QueueCounters.FirstOrDefaultAsync(
                    q => q.QueueDate == today && q.RoomId == roomId && q.Shift == shift && q.Channel == channel, ct);
                if (counter == null)
                {
                    counter = new QueueCounter { QueueDate = today, RoomId = roomId, Shift = shift, Channel = channel, LastNumber = 0 };
                    _context.QueueCounters.Add(counter);
                }
                counter.LastNumber++;
                nextNumber = counter.LastNumber;
            }

            string? oldQueueNumber = app.QueueNumber;
            string newQueueNumber = (channel == BookingChannel.Web ? "O" : "W") + nextNumber.ToString("D2");

            app.QueueNumber = newQueueNumber;
            app.StatusId = (int)AppointmentStatusId.ReadyForDoctor;
            app.CalledAt = null;
            app.UpdatedAt = nowLocal;

            _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
            {
                AppointmentId = app.Id,
                OldStatusId = (int)AppointmentStatusId.Skipped,
                NewStatusId = (int)AppointmentStatusId.ReadyForDoctor,
                PerformedBy = actorAccountId,
                ChangedAt = nowLocal
            });

            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = app.PatientId,
                Action = "REQUEUE_SKIPPED",
                EntityName = nameof(Appointment),
                EntityId = app.Id,
                IsSuccess = true,
                Severity = "INFO",
                OccurredAt = nowLocal,
                Details = $"Số cũ: {oldQueueNumber ?? "—"} -> Số mới: {newQueueNumber} | Người cấp: #{actorAccountId} | Thời điểm: {nowLocal:dd/MM/yyyy HH:mm:ss}"
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success(newQueueNumber);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
