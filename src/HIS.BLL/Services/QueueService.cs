using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HIS.BLL.Services;

public class QueueService : IQueueService
{
    private const int RoomQueueLockNamespace = 77031;

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly QueueDispatchPolicy _policy;
    private readonly IOptions<BookingOptions> _options;
    private readonly ISystemConfigurationService? _configService;

    public QueueService(AppDbContext context, TimeProvider timeProvider, ISystemConfigurationService? configService = null)
        : this(context, timeProvider, new QueueDispatchPolicy(timeProvider),
            Microsoft.Extensions.Options.Options.Create(new BookingOptions()), configService) { }

    public QueueService(AppDbContext context, TimeProvider timeProvider, QueueDispatchPolicy policy, IOptions<BookingOptions> options)
        : this(context, timeProvider, policy, options, null) { }

    public QueueService(
        AppDbContext context,
        TimeProvider timeProvider,
        QueueDispatchPolicy policy,
        IOptions<BookingOptions> options,
        ISystemConfigurationService? configService)
    {
        _context = context;
        _timeProvider = timeProvider;
        _policy = policy;
        _options = options;
        _configService = configService;
    }

    private Task<BookingOptions> GetBookingOptionsAsync(CancellationToken ct) =>
        _configService?.GetBookingOptionsAsync(ct) ?? Task.FromResult(_options.Value);

    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    public static ExamShift ResolveShift(DateTime dt) =>
        dt.Hour < 12 ? ExamShift.Morning : ExamShift.Afternoon;

    /// <summary>
    /// Quy tắc xác định ca khám thống nhất cho cả màn hình TV (GetQueueBoardAsync),
    /// gọi số (CallNextPatientDetailAsync) và gọi lại (RecallCurrentPatientAsync).
    /// </summary>
    public static ExamShift ResolveAppointmentShift(Appointment appointment) =>
        ResolveShift(appointment.Slot?.StartTime ?? appointment.CheckedInAt ?? appointment.CreatedAt);

    public static List<Appointment> FilterAppointmentsForShift(IEnumerable<Appointment> appointments, ExamShift shift) =>
        appointments.Where(a => ResolveAppointmentShift(a) == shift).ToList();

    private static int BuildRoomShiftLockKey(DateOnly date, int roomId, ExamShift shift)
    {
        unchecked
        {
            return (roomId * 397) ^ (date.DayNumber * 17) ^ ((int)shift + 1);
        }
    }

    public async Task<Result<int>> CallNextPatientAsync(int roomId, int doctorAccountId, CancellationToken ct = default)
    {
        var detail = await CallNextPatientDetailAsync(roomId, doctorAccountId, ct);
        if (!detail.IsSuccess || detail.Value == null)
        {
            return Result.Failure<int>(detail.Error);
        }

        return Result<int>.Success(detail.Value.AppointmentId);
    }

    public virtual async Task<Result<CalledPatientDto>> CallNextPatientDetailAsync(int roomId, int doctorAccountId, CancellationToken ct = default)
    {
        var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == doctorAccountId, ct);
        var deptHead = doctor == null
            ? await _context.DepartmentHeads.AsNoTracking().FirstOrDefaultAsync(dh => dh.AccountId == doctorAccountId, ct)
            : null;

        int? departmentId = deptHead?.DepartmentId ?? doctor?.DepartmentId;
        var now = LocalNow;
        var today = DateOnly.FromDateTime(now);
        var shift = ResolveShift(now);

        // Bổ sung #1: tự phân giải roomId thật khi caller truyền roomId <= 0
        var resolvedRoomId = await ResolveRoomIdAsync(roomId, doctor, deptHead, today, shift, ct);
        if (resolvedRoomId <= 0)
        {
            return Result.Failure<CalledPatientDto>(
                "NO_PATIENT",
                "Hiện không có phòng khám trực hoặc bệnh nhân đủ điều kiện sinh hiệu đang chờ gọi.");
        }

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);

            var callNow = LocalNow;
            var callDate = DateOnly.FromDateTime(callNow);
            var callShift = ResolveShift(callNow);
            var dayStart = callDate.ToDateTime(TimeOnly.MinValue);
            var dayEnd = dayStart.AddDays(1);

            if (_context.Database.IsNpgsql())
            {
                var lockKey = BuildRoomShiftLockKey(callDate, resolvedRoomId, callShift);
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({RoomQueueLockNamespace}, {lockKey})", ct);
            }

            var roomState = await GetOrCreateRoomStateAsync(callDate, resolvedRoomId, callShift, callNow, ct);
            var dispatchState = QueueDispatchState.FromEntity(roomState);

            // Bổ sung #2: bao gồm cả ca (StatusId == InProgress && QueueStage == ReadyForResultReview)
            var query = _context.Appointments
                .Include(a => a.Patient)
                .Include(a => a.Room)
                .Include(a => a.Doctor)
                .Include(a => a.Slot)
                .Include(a => a.VitalSigns)
                .Where(a => a.RoomId == resolvedRoomId)
                .Where(a => (a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && (a.VitalSigns != null || a.PriorityLevel >= 3))
                         || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3)
                         || (a.StatusId == (int)AppointmentStatusId.InProgress && a.QueueStage == QueueStage.ReadyForResultReview))
                .Where(a => (a.Slot != null && a.Slot.StartTime >= dayStart && a.Slot.StartTime < dayEnd)
                         || (a.Slot == null && a.CreatedAt >= dayStart && a.CreatedAt < dayEnd));

            if (doctor != null)
            {
                query = query.Where(a => a.DoctorId == doctor.Id || a.DoctorId == null);
            }
            else if (departmentId.HasValue && departmentId.Value > 0)
            {
                query = query.Where(a => a.DepartmentId == departmentId.Value || (a.Doctor != null && a.Doctor.DepartmentId == departmentId.Value));
            }

            var appointments = FilterAppointmentsForShift(await query.ToListAsync(ct), callShift);
            if (appointments.Count == 0)
            {
                return Result.Failure<CalledPatientDto>(
                    "NO_PATIENT",
                    "Hiện không có bệnh nhân nào đủ điều kiện sinh hiệu hoặc chờ đọc kết quả CLS trong ca hiện tại.");
            }

            var candidates = appointments.Select(ToCandidate).ToList();
            var selection = _policy.SelectNextAt(candidates, dispatchState, await GetBookingOptionsAsync(ct), callNow);

            if (selection.Selected == null)
            {
                return Result.Failure<CalledPatientDto>(
                    "NO_PATIENT",
                    "Hiện không có bệnh nhân nào sẵn sàng gọi trong hàng đợi.");
            }

            var chosenApp = appointments.Single(a => a.Id == selection.Selected.AppointmentId);

            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({chosenApp.Id})", ct);
            }

            // Bổ sung #2: Nếu ca đang ở InProgress + ReadyForResultReview thì KHÔNG đẩy transition InProgress -> InProgress vào AppointmentStateMachine
            if (chosenApp.StatusId == (int)AppointmentStatusId.InProgress &&
                chosenApp.QueueStage == QueueStage.ReadyForResultReview)
            {
                chosenApp.QueueStage = QueueStage.InConsultation;
                chosenApp.CalledAt = callNow;
                chosenApp.UpdatedAt = callNow;
            }
            else if (chosenApp.StatusId == (int)AppointmentStatusId.ReadyForDoctor
                || (chosenApp.StatusId == (int)AppointmentStatusId.CheckedIn && chosenApp.PriorityLevel >= 3))
            {
                var oldStatus = (AppointmentStatusId)chosenApp.StatusId;
                if (!AppointmentStateMachine.CanTransition(oldStatus, AppointmentStatusId.InProgress, chosenApp.PriorityLevel))
                {
                    return Result.Failure<CalledPatientDto>("INVALID_STATE", "Không thể chuyển trạng thái lượt khám sang Đang khám.");
                }

                chosenApp.StatusId = (int)AppointmentStatusId.InProgress;
                chosenApp.QueueStage = QueueStage.InConsultation;
                chosenApp.CalledAt = callNow;
                chosenApp.UpdatedAt = callNow;

                _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
                {
                    AppointmentId = chosenApp.Id,
                    OldStatusId = (int)oldStatus,
                    NewStatusId = (int)AppointmentStatusId.InProgress,
                    PerformedBy = doctorAccountId,
                    ChangedAt = callNow
                });
            }
            else
            {
                return Result.Failure<CalledPatientDto>("INVALID_STATE", "Trạng thái lượt khám vừa thay đổi. Vui lòng thử lại.");
            }

            selection.NextState.ApplyToEntity(roomState);
            roomState.CurrentAppointmentId = chosenApp.Id;
            roomState.LastCalledAt = callNow;
            roomState.RecallCount = 0;
            roomState.UpdatedAt = callNow;

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return Result<CalledPatientDto>.Success(BuildCalledDto(chosenApp, selection.Tier, callNow, 0));
        });
    }

    public async Task<Result<CalledPatientDto>> RecallCurrentPatientAsync(int roomId, int doctorAccountId, CancellationToken ct = default)
    {
        var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == doctorAccountId, ct);
        var deptHead = doctor == null
            ? await _context.DepartmentHeads.AsNoTracking().FirstOrDefaultAsync(dh => dh.AccountId == doctorAccountId, ct)
            : null;

        var now = LocalNow;
        var today = DateOnly.FromDateTime(now);
        var shift = ResolveShift(now);

        var resolvedRoomId = await ResolveRoomIdAsync(roomId, doctor, deptHead, today, shift, ct);
        if (resolvedRoomId <= 0)
        {
            return Result.Failure<CalledPatientDto>("NO_ROOM", "Không xác định được phòng khám để gọi lại.");
        }

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);

            var callNow = LocalNow;
            var callDate = DateOnly.FromDateTime(callNow);
            var callShift = ResolveShift(callNow);

            if (_context.Database.IsNpgsql())
            {
                var lockKey = BuildRoomShiftLockKey(callDate, resolvedRoomId, callShift);
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({RoomQueueLockNamespace}, {lockKey})", ct);
            }

            var roomState = await GetOrCreateRoomStateAsync(callDate, resolvedRoomId, callShift, callNow, ct);
            Appointment? currentApp = null;

            if (roomState.CurrentAppointmentId.HasValue)
            {
                currentApp = await _context.Appointments
                    .Include(a => a.Patient)
                    .Include(a => a.Room)
                    .Include(a => a.Doctor)
                    .FirstOrDefaultAsync(a => a.Id == roomState.CurrentAppointmentId.Value, ct);
            }

            if (currentApp == null || currentApp.StatusId != (int)AppointmentStatusId.InProgress)
            {
                var dayStart = callDate.ToDateTime(TimeOnly.MinValue);
                var dayEnd = dayStart.AddDays(1);
                var recallCandidates = await _context.Appointments
                    .Include(a => a.Patient)
                    .Include(a => a.Room)
                    .Include(a => a.Doctor)
                    .Include(a => a.Slot)
                    .Where(a => a.RoomId == resolvedRoomId
                             && a.StatusId == (int)AppointmentStatusId.InProgress
                             && a.QueueStage == QueueStage.InConsultation
                             && ((a.Slot != null && a.Slot.StartTime >= dayStart && a.Slot.StartTime < dayEnd)
                                 || (a.Slot == null && a.CreatedAt >= dayStart && a.CreatedAt < dayEnd)))
                    .OrderByDescending(a => a.CalledAt ?? a.UpdatedAt)
                    .ToListAsync(ct);
                currentApp = recallCandidates.FirstOrDefault(a => ResolveAppointmentShift(a) == callShift);
            }

            if (currentApp == null)
            {
                return Result.Failure<CalledPatientDto>("NO_CURRENT_PATIENT", "Chưa có bệnh nhân nào đang được mời vào phòng để gọi lại.");
            }

            roomState.CurrentAppointmentId = currentApp.Id;
            roomState.RecallCount++;
            roomState.LastCalledAt = callNow;
            roomState.UpdatedAt = callNow;

            currentApp.CalledAt = callNow;
            currentApp.UpdatedAt = callNow;

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            var tier = currentApp.PriorityLevel >= 3 ? QueueDispatchTier.Emergency
                : currentApp.PriorityLevel >= 1 ? QueueDispatchTier.HighPriority
                : currentApp.BookingChannel == BookingChannel.Web && !currentApp.IsLateArrival ? QueueDispatchTier.ScheduledBranchA
                : QueueDispatchTier.WalkInBranchB;

            return Result<CalledPatientDto>.Success(BuildCalledDto(currentApp, tier, callNow, roomState.RecallCount));
        });
    }

    // Accept rows written before status 11 existed, as well as rows from the single-queue workflow.
    internal static bool IsSkipped(Appointment app) =>
        app.StatusId == (int)AppointmentStatusId.Skipped ||
        (app.StatusId == (int)AppointmentStatusId.ReadyForDoctor && app.QueueStage == QueueStage.Skipped && !app.IsReinserted);

    public Task<Result> SkipPatientAsync(int appointmentId, int doctorAccountId, CancellationToken ct = default) =>
        SkipAsync(appointmentId, doctorAccountId, ct: ct);

    public async Task<Result> ReinsertSkippedPatientAsync(int appointmentId, int actorAccountId, CancellationToken ct = default) =>
        await RequeueSkippedAsync(appointmentId, actorAccountId, ct);

    public async Task<Result> SkipAsync(int appointmentId, int actorAccountId, string? reason = null, CancellationToken ct = default)
    {
        if (appointmentId <= 0 || actorAccountId <= 0)
            return Result.Failure("VALIDATION", "Thông tin lượt khám hoặc nhân viên không hợp lệ.");

        var actorDeptId = await ResolveStaffDepartmentIdAsync(actorAccountId, ct);
        if (actorDeptId == -1)
            return Result.Failure("Forbidden", "Tài khoản không có quyền thao tác hàng đợi.");

        int waitMinutes = _configService == null ? 0 : await _configService.GetIntAsync("QUEUE_SKIP_WAIT_MINUTES", 0, ct);
        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            var app = await LoadQueueAppointmentForUpdateAsync(appointmentId, ct);
            if (app == null)
                return Result.Failure("NotFound", "Không tìm thấy lượt khám.");
            if (actorDeptId.HasValue && app.DepartmentId.HasValue && app.DepartmentId != actorDeptId)
                return Result.Failure("Forbidden", "Lượt khám thuộc khoa khác.");

            var now = LocalNow;
            var previous = (AppointmentStatusId)app.StatusId;
            if (IsSkipped(app) || !AppointmentStateMachine.CanTransition(previous, AppointmentStatusId.Skipped))
                return Result.Failure("InvalidState", "Không thể bỏ qua lượt khám ở trạng thái hiện tại.");
            if (app.MedicalRecord != null)
                return Result.Failure("HAS_RECORD", "Ca khám đã lập bệnh án, không thể bỏ qua lượt.");
            if (waitMinutes > 0 && (!app.CalledAt.HasValue || (now - app.CalledAt.Value).TotalMinutes < waitMinutes))
                return Result.Failure("WAIT_REQUIRED", $"Cần chờ tối thiểu {waitMinutes} phút sau khi gọi số mới được phép bỏ qua lượt.");

            RecordQueueTransition(app, AppointmentStatusId.Skipped, actorAccountId, now);
            app.QueueStage = QueueStage.Skipped;
            app.SkipCount++;
            app.SkippedAt = now;
            app.IsReinserted = false;
            app.ReinsertAtCallSeq = null;
            app.UpdatedAt = now;

            if (app.RoomId.HasValue)
            {
                var date = DateOnly.FromDateTime(app.Slot?.StartTime ?? app.CheckedInAt ?? app.CreatedAt);
                var shift = ResolveAppointmentShift(app);
                var roomState = await _context.RoomQueueStates
                    .FirstOrDefaultAsync(r => r.QueueDate == date && r.RoomId == app.RoomId.Value && r.Shift == shift, ct);
                if (roomState?.CurrentAppointmentId == app.Id)
                {
                    roomState.CurrentAppointmentId = null;
                    roomState.RecallCount = 0;
                    roomState.UpdatedAt = now;
                }
            }

            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = app.PatientId,
                Action = "SKIP_QUEUE_PATIENT",
                EntityName = nameof(Appointment),
                EntityId = app.Id,
                IsSuccess = true,
                Details = $"Số {app.QueueNumber}: {previous} -> Skipped | Lý do: {(string.IsNullOrWhiteSpace(reason) ? "Vắng mặt khi gọi số" : reason.Trim())}",
                OccurredAt = now
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success();
        });
    }

    public async Task<Result<string>> RequeueSkippedAsync(int appointmentId, int actorAccountId, CancellationToken ct = default)
    {
        if (appointmentId <= 0 || actorAccountId <= 0)
            return Result.Failure<string>("VALIDATION", "Thông tin lượt khám hoặc nhân viên không hợp lệ.");

        var actorDeptId = await ResolveStaffDepartmentIdAsync(actorAccountId, ct);
        if (actorDeptId == -1)
            return Result.Failure<string>("Forbidden", "Tài khoản không có quyền chèn lại lượt gọi nhỡ.");

        var options = await GetBookingOptionsAsync(ct);
        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            var app = await LoadQueueAppointmentForUpdateAsync(appointmentId, ct);
            if (app == null)
                return Result.Failure<string>("NotFound", "Không tìm thấy lượt khám.");
            if (actorDeptId.HasValue && app.DepartmentId.HasValue && app.DepartmentId != actorDeptId)
                return Result.Failure<string>("Forbidden", "Lượt khám thuộc khoa khác.");
            if (!IsSkipped(app))
                return Result.Failure<string>("CONCURRENCY", "Lượt khám không còn trong danh sách gọi nhỡ.");
            if (app.RoomId is not > 0 || string.IsNullOrWhiteSpace(app.QueueNumber))
                return Result.Failure<string>("INVALID_STATE", "Lượt khám chưa có phòng hoặc số thứ tự.");

            var now = LocalNow;
            var date = DateOnly.FromDateTime(app.Slot?.StartTime ?? app.CheckedInAt ?? app.CreatedAt);
            var shift = ResolveAppointmentShift(app);
            var roomState = await GetOrCreateRoomStateAsync(date, app.RoomId.Value, shift, now, ct);

            // A patient skipped before triage must still be able to have vital signs recorded.
            var next = app.VitalSigns == null && app.PriorityLevel < 3
                ? AppointmentStatusId.CheckedIn : AppointmentStatusId.ReadyForDoctor;
            RecordQueueTransition(app, next, actorAccountId, now);
            app.CalledAt = null;
            app.QueueStage = QueueStage.WaitingNewExam;
            app.IsReinserted = true;
            app.ReinsertAtCallSeq = roomState.TotalCallsCount + Math.Max(0, options.ReinsertAfterTurns);
            app.ReadyAt = now;
            app.UpdatedAt = now;

            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = app.PatientId,
                Action = "REINSERT_QUEUE_PATIENT",
                EntityName = nameof(Appointment),
                EntityId = app.Id,
                IsSuccess = true,
                Details = $"Số {app.QueueNumber}: Skipped -> {next}",
                OccurredAt = now
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success(app.QueueNumber);
        });
    }

    private void RecordQueueTransition(Appointment app, AppointmentStatusId next, int actorAccountId, DateTime now)
    {
        if (app.StatusId == (int)next) return;
        _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
        {
            AppointmentId = app.Id,
            OldStatusId = app.StatusId,
            NewStatusId = (int)next,
            PerformedBy = actorAccountId,
            ChangedAt = now
        });
        app.StatusId = (int)next;
    }

    private async Task<Appointment?> LoadQueueAppointmentForUpdateAsync(int appointmentId, CancellationToken ct)
    {
        if (_context.Database.IsNpgsql())
        {
            // Match CallNextPatientDetailAsync: lock the room before locking the appointment.
            var location = await _context.Appointments.AsNoTracking()
                .Where(a => a.Id == appointmentId)
                .Select(a => new { a.RoomId, Start = a.Slot != null ? a.Slot.StartTime : a.CheckedInAt ?? a.CreatedAt })
                .SingleOrDefaultAsync(ct);
            if (location?.RoomId is int roomId)
            {
                var key = BuildRoomShiftLockKey(DateOnly.FromDateTime(location.Start), roomId, ResolveShift(location.Start));
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({RoomQueueLockNamespace}, {key})", ct);
            }
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({appointmentId})", ct);
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM appointments WHERE id = {appointmentId} FOR UPDATE", ct);
        }

        return await _context.Appointments
            .Include(a => a.MedicalRecord)
            .Include(a => a.VitalSigns)
            .Include(a => a.Slot)
            .FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
    }

    public async Task<Result> MarkReadyForResultReviewAsync(int appointmentId, int actorAccountId, CancellationToken ct = default)
    {
        var actorDeptId = await ResolveStaffDepartmentIdAsync(actorAccountId, ct);
        if (actorDeptId == -1)
        {
            return Result.Failure("Forbidden", "Tài khoản không có quyền đưa ca vào chờ đọc kết quả CLS.");
        }

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);

            var app = await _context.Appointments
                .Include(a => a.Slot)
                .FirstOrDefaultAsync(a => a.Id == appointmentId, ct);

            if (app == null)
            {
                return Result.Failure("NotFound", "Không tìm thấy lượt khám.");
            }

            if (actorDeptId.HasValue && app.DepartmentId.HasValue && app.DepartmentId != actorDeptId)
            {
                return Result.Failure("Forbidden", "Lượt khám thuộc khoa khác.");
            }

            if (app.StatusId != (int)AppointmentStatusId.InProgress)
            {
                return Result.Failure("InvalidState", "Chỉ ca đang khám (chờ kết quả CLS) mới có thể đưa vào hàng đọc kết quả.");
            }

            var now = LocalNow;
            app.QueueStage = QueueStage.ReadyForResultReview;
            app.ReadyAt = now;
            app.UpdatedAt = now;

            if (app.RoomId.HasValue)
            {
                var date = DateOnly.FromDateTime(now);
                var shift = ResolveShift(now);
                var roomState = await _context.RoomQueueStates
                    .FirstOrDefaultAsync(r => r.QueueDate == date && r.RoomId == app.RoomId.Value && r.Shift == shift, ct);
                if (roomState != null && roomState.CurrentAppointmentId == app.Id)
                {
                    roomState.CurrentAppointmentId = null;
                    roomState.RecallCount = 0;
                    roomState.UpdatedAt = now;
                }
            }

            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorAccountId,
                PatientId = app.PatientId,
                Action = "MARK_READY_RESULT_REVIEW",
                OccurredAt = now
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success();
        });
    }

    public async Task<Result<QueueBoardDto>> GetQueueBoardAsync(
        int roomId,
        DateOnly? date = null,
        ExamShift? shift = null,
        bool codeOnlyPrivacy = false,
        CancellationToken ct = default)
    {
        var room = await _context.ClinicRooms
            .AsNoTracking()
            .Include(r => r.Department)
            .FirstOrDefaultAsync(r => r.Id == roomId && r.IsActive, ct);

        if (room == null)
        {
            return Result.Failure<QueueBoardDto>("NotFound", "Không tìm thấy phòng khám hoạt động.");
        }

        var now = LocalNow;
        var targetDate = date ?? DateOnly.FromDateTime(now);
        var targetShift = shift ?? ResolveShift(now);
        var dayStart = targetDate.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);

        var schedule = await _context.DoctorSchedules
            .AsNoTracking()
            .Include(s => s.Doctor)
            .Where(s => s.RoomId == roomId
                     && s.WorkDate == targetDate
                     && s.Shift == targetShift
                     && s.Status == DoctorScheduleStatus.Approved)
            .OrderBy(s => s.StartTime)
            .FirstOrDefaultAsync(ct);

        var roomState = await _context.RoomQueueStates
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.QueueDate == targetDate && r.RoomId == roomId && r.Shift == targetShift, ct);

        var roomAppointments = await _context.Appointments
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Room)
            .Include(a => a.Doctor)
            .Include(a => a.Slot)
            .Include(a => a.VitalSigns)
            .Where(a => a.RoomId == roomId)
            .Where(a => (a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && (a.VitalSigns != null || a.PriorityLevel >= 3))
                     || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3)
                     || a.StatusId == (int)AppointmentStatusId.Skipped
                     || a.StatusId == (int)AppointmentStatusId.InProgress)
            .Where(a => (a.Slot != null && a.Slot.StartTime >= dayStart && a.Slot.StartTime < dayEnd)
                     || (a.Slot == null && a.CreatedAt >= dayStart && a.CreatedAt < dayEnd))
            .ToListAsync(ct);

        var shiftAppointments = FilterAppointmentsForShift(roomAppointments, targetShift);

        Appointment? currentApp = null;
        if (roomState?.CurrentAppointmentId != null)
        {
            currentApp = shiftAppointments.FirstOrDefault(a =>
                a.Id == roomState.CurrentAppointmentId.Value
                && a.StatusId == (int)AppointmentStatusId.InProgress
                && a.QueueStage == QueueStage.InConsultation);
        }

        currentApp ??= shiftAppointments
            .Where(a => a.StatusId == (int)AppointmentStatusId.InProgress && a.QueueStage == QueueStage.InConsultation)
            .OrderByDescending(a => a.CalledAt ?? a.UpdatedAt)
            .FirstOrDefault();

        CalledPatientDto? currentlyCalled = currentApp == null
            ? null
            : BuildCalledDto(
                currentApp,
                InferTierForCurrent(currentApp),
                roomState?.LastCalledAt ?? currentApp.CalledAt ?? now,
                roomState?.CurrentAppointmentId == currentApp.Id ? roomState.RecallCount : 0,
                codeOnlyPrivacy);

        var waitingApps = shiftAppointments
            .Where(a => (a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && a.QueueStage != QueueStage.Skipped)
                     || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3 && a.QueueStage != QueueStage.Skipped)
                     || (a.StatusId == (int)AppointmentStatusId.InProgress && a.QueueStage == QueueStage.ReadyForResultReview))
            .ToList();

        var appMap = waitingApps.ToDictionary(a => a.Id);
        var candidates = waitingApps.Select(ToCandidate).ToList();
        var opts = await GetBookingOptionsAsync(ct);
        var simulated = _policy.SimulateOrderAt(candidates, QueueDispatchState.FromEntity(roomState), opts, now);

        var branchA = new List<QueueBoardItemDto>();
        var branchB = new List<QueueBoardItemDto>();
        var resultReviews = new List<QueueBoardItemDto>();

        foreach (var entry in simulated)
        {
            var app = appMap[entry.Candidate.AppointmentId];
            var item = new QueueBoardItemDto(
                entry.ExpectedOrder,
                app.Id,
                app.QueueNumber ?? QueuePriorityRules.FormatQueueNumber(app.BookingChannel, app.QueueSequence ?? app.Id),
                QueuePriorityRules.MaskPatientName(app.Patient.FullName, app.Patient.DateOfBirth, codeOnlyPrivacy),
                app.Patient.DateOfBirth.Year,
                app.BookingChannel,
                app.IsLateArrival,
                app.IsReinserted,
                app.PriorityLevel,
                app.PriorityReason,
                app.QueueStage,
                app.Slot?.StartTime,
                entry.WaitingMinutes,
                entry.IsAgingWarning,
                entry.IsAgingTriggered,
                QueueDispatchPolicy.GetTierLabel(entry.Tier));

            if (app.QueueStage == QueueStage.ReadyForResultReview)
            {
                resultReviews.Add(item);
            }
            else if (QueueDispatchPolicy.IsEffectiveBranchA(entry.Candidate))
            {
                branchA.Add(item);
            }
            else
            {
                branchB.Add(item);
            }
        }

        var skippedItems = shiftAppointments
            .Where(IsSkipped)
            .OrderBy(a => a.SkippedAt ?? a.UpdatedAt)
            .Select((app, idx) => new QueueBoardItemDto(
                idx + 1,
                app.Id,
                app.QueueNumber ?? QueuePriorityRules.FormatQueueNumber(app.BookingChannel, app.QueueSequence ?? app.Id),
                QueuePriorityRules.MaskPatientName(app.Patient.FullName, app.Patient.DateOfBirth, codeOnlyPrivacy),
                app.Patient.DateOfBirth.Year,
                app.BookingChannel,
                app.IsLateArrival,
                app.IsReinserted,
                app.PriorityLevel,
                app.PriorityReason,
                QueueStage.Skipped,
                app.Slot?.StartTime,
                Math.Max(0, (int)Math.Floor((now - (app.SkippedAt ?? app.UpdatedAt)).TotalMinutes)),
                false,
                false,
                "Gọi nhỡ (Skip)"))
            .ToList();

        var doctorName = schedule?.Doctor?.FullName
            ?? currentApp?.Doctor?.FullName
            ?? shiftAppointments.Select(a => a.Doctor?.FullName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            ?? "Bác sĩ phụ trách phòng";

        var ruleSummary =
            $"QUY TẮC: Cấp cứu -> Ưu tiên Luật KBCB 2023 (Trẻ <6T, ≥75T, Thai phụ, Khuyết tật, Người có công) -> {opts.InterleaveA} Đặt trước (A) : {opts.InterleaveB} Trực tiếp (B) -> Chờ ≥{opts.AgingThresholdMinutes}p -> {opts.NewExamPerResultReview} Khám mới : 1 Đọc KQ CLS";

        return Result<QueueBoardDto>.Success(new QueueBoardDto(
            room.Id,
            room.RoomNumber,
            room.RoomName,
            room.Department.Name,
            doctorName,
            targetShift,
            now,
            currentlyCalled,
            branchA,
            branchB,
            resultReviews,
            skippedItems,
            simulated.Count,
            ruleSummary));
    }

    public async Task<IReadOnlyList<QueueRoomOptionDto>> GetActiveQueueRoomsAsync(int? departmentId = null, CancellationToken ct = default)
    {
        var now = LocalNow;
        var today = DateOnly.FromDateTime(now);
        var shift = ResolveShift(now);

        var roomsQuery = _context.ClinicRooms
            .AsNoTracking()
            .Include(r => r.Department)
            .Where(r => r.IsActive);

        if (departmentId.HasValue && departmentId.Value > 0)
        {
            roomsQuery = roomsQuery.Where(r => r.DepartmentId == departmentId.Value);
        }

        var rooms = await roomsQuery
            .OrderBy(r => r.Department.Name)
            .ThenBy(r => r.RoomNumber)
            .ToListAsync(ct);

        var roomIds = rooms.Select(r => r.Id).ToList();
        var schedules = await _context.DoctorSchedules
            .AsNoTracking()
            .Include(s => s.Doctor)
            .Where(s => s.RoomId != null
                     && roomIds.Contains(s.RoomId.Value)
                     && s.WorkDate == today
                     && s.Shift == shift
                     && s.Status == DoctorScheduleStatus.Approved)
            .ToListAsync(ct);

        var doctorByRoom = schedules
            .GroupBy(s => s.RoomId!.Value)
            .ToDictionary(g => g.Key, g => g.First().Doctor.FullName);

        return rooms.Select(r => new QueueRoomOptionDto(
            r.Id,
            r.DepartmentId,
            r.Department.Name,
            r.RoomNumber,
            r.RoomName,
            doctorByRoom.TryGetValue(r.Id, out var docName) ? docName : null)).ToList();
    }

    private async Task<int> ResolveRoomIdAsync(
        int requestedRoomId,
        Doctor? doctor,
        DepartmentHead? deptHead,
        DateOnly today,
        ExamShift shift,
        CancellationToken ct)
    {
        if (requestedRoomId > 0)
        {
            return requestedRoomId;
        }

        var dayStart = today.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);

        if (doctor != null)
        {
            var activeShiftRoomId = await _context.DoctorSchedules
                .AsNoTracking()
                .Where(s => s.DoctorId == doctor.Id
                         && s.WorkDate == today
                         && s.Shift == shift
                         && s.Status == DoctorScheduleStatus.Approved
                         && s.RoomId != null)
                .Select(s => s.RoomId!.Value)
                .FirstOrDefaultAsync(ct);

            if (activeShiftRoomId > 0)
            {
                return activeShiftRoomId;
            }

            var anyTodayRoomId = await _context.DoctorSchedules
                .AsNoTracking()
                .Where(s => s.DoctorId == doctor.Id
                         && s.WorkDate == today
                         && s.Status == DoctorScheduleStatus.Approved
                         && s.RoomId != null)
                .Select(s => s.RoomId!.Value)
                .FirstOrDefaultAsync(ct);

            if (anyTodayRoomId > 0)
            {
                return anyTodayRoomId;
            }

            var candidateRoomId = await _context.Appointments
                .AsNoTracking()
                .Where(a => a.DoctorId == doctor.Id
                         && a.RoomId != null
                         && ((a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && (a.VitalSigns != null || a.PriorityLevel >= 3))
                             || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3)
                             || a.StatusId == (int)AppointmentStatusId.InProgress)
                         && ((a.Slot != null && a.Slot.StartTime >= dayStart && a.Slot.StartTime < dayEnd)
                             || (a.Slot == null && a.CreatedAt >= dayStart && a.CreatedAt < dayEnd)))
                .OrderByDescending(a => a.PriorityLevel)
                .ThenBy(a => a.ReadyAt ?? a.CheckedInAt ?? a.CreatedAt)
                .Select(a => a.RoomId!.Value)
                .FirstOrDefaultAsync(ct);

            if (candidateRoomId > 0)
            {
                return candidateRoomId;
            }
        }

        int? deptId = deptHead?.DepartmentId ?? doctor?.DepartmentId;
        if (deptId.HasValue && deptId.Value > 0)
        {
            var deptCandidateRoom = await _context.Appointments
                .AsNoTracking()
                .Where(a => a.DepartmentId == deptId.Value
                         && a.RoomId != null
                         && ((a.StatusId == (int)AppointmentStatusId.ReadyForDoctor && (a.VitalSigns != null || a.PriorityLevel >= 3))
                             || (a.StatusId == (int)AppointmentStatusId.CheckedIn && a.PriorityLevel >= 3)
                             || a.StatusId == (int)AppointmentStatusId.InProgress)
                         && ((a.Slot != null && a.Slot.StartTime >= dayStart && a.Slot.StartTime < dayEnd)
                             || (a.Slot == null && a.CreatedAt >= dayStart && a.CreatedAt < dayEnd)))
                .Select(a => a.RoomId!.Value)
                .FirstOrDefaultAsync(ct);

            if (deptCandidateRoom > 0)
            {
                return deptCandidateRoom;
            }

            return await _context.ClinicRooms
                .AsNoTracking()
                .Where(r => r.DepartmentId == deptId.Value && r.IsActive)
                .OrderBy(r => r.RoomNumber)
                .Select(r => r.Id)
                .FirstOrDefaultAsync(ct);
        }

        return 0;
    }

    private async Task<int?> ResolveStaffDepartmentIdAsync(int accountId, CancellationToken ct)
    {
        var account = await _context.Accounts
            .AsNoTracking()
            .Include(a => a.Role)
            .FirstOrDefaultAsync(a => a.Id == accountId && a.IsActive, ct);

        if (account == null)
        {
            return -1;
        }

        var roleCode = account.Role.Code.Trim().ToUpperInvariant();
        if (roleCode == Security.RolePermissions.AdminRole)
        {
            return null;
        }

        var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == accountId, ct);
        if (doctor != null) return doctor.DepartmentId;

        var deptHead = await _context.DepartmentHeads.AsNoTracking().FirstOrDefaultAsync(dh => dh.AccountId == accountId, ct);
        if (deptHead != null) return deptHead.DepartmentId;

        var nurse = await _context.Nurses.AsNoTracking().FirstOrDefaultAsync(n => n.AccountId == accountId, ct);
        if (nurse?.DepartmentId != null) return nurse.DepartmentId;

        return -1;
    }

    private async Task<RoomQueueState> GetOrCreateRoomStateAsync(
        DateOnly date,
        int roomId,
        ExamShift shift,
        DateTime now,
        CancellationToken ct)
    {
        var state = await _context.RoomQueueStates
            .FirstOrDefaultAsync(r => r.QueueDate == date && r.RoomId == roomId && r.Shift == shift, ct);

        if (state == null)
        {
            state = new RoomQueueState
            {
                QueueDate = date,
                RoomId = roomId,
                Shift = shift,
                UpdatedAt = now
            };
            _context.RoomQueueStates.Add(state);
        }

        return state;
    }

    public static QueueCandidate ToCandidate(Appointment a)
    {
        var seq = a.QueueSequence ?? QueuePriorityRules.ParseQueueSequence(a.QueueNumber, a.Id);
        var queueNo = !string.IsNullOrWhiteSpace(a.QueueNumber)
            ? a.QueueNumber
            : QueuePriorityRules.FormatQueueNumber(a.BookingChannel, seq);
        var readyAt = a.ReadyAt ?? a.VitalSigns?.RecordedAt ?? a.CheckedInAt ?? a.CreatedAt;

        return new QueueCandidate(
            a.Id,
            queueNo,
            seq,
            a.BookingChannel,
            a.PriorityLevel,
            a.PriorityReason,
            a.QueueStage,
            a.IsLateArrival,
            a.IsReinserted,
            a.Slot?.StartTime,
            readyAt,
            a.ReinsertAtCallSeq,
            a.SkipCount);
    }

    private static QueueDispatchTier InferTierForCurrent(Appointment app) =>
        app.PriorityLevel >= 3 ? QueueDispatchTier.Emergency
        : app.PriorityLevel >= 1 ? QueueDispatchTier.HighPriority
        : app.BookingChannel == BookingChannel.Web && !app.IsLateArrival && !app.IsReinserted
            ? QueueDispatchTier.ScheduledBranchA
            : QueueDispatchTier.WalkInBranchB;

    private static CalledPatientDto BuildCalledDto(
        Appointment app,
        QueueDispatchTier tier,
        DateTime calledAt,
        int recallCount,
        bool codeOnlyPrivacy = false)
    {
        var seq = app.QueueSequence ?? QueuePriorityRules.ParseQueueSequence(app.QueueNumber, app.Id);
        var queueNo = !string.IsNullOrWhiteSpace(app.QueueNumber)
            ? app.QueueNumber
            : QueuePriorityRules.FormatQueueNumber(app.BookingChannel, seq);

        return new CalledPatientDto(
            app.Id,
            app.AppointmentCode,
            queueNo,
            seq,
            app.Patient.FullName,
            QueuePriorityRules.MaskPatientName(app.Patient.FullName, app.Patient.DateOfBirth, codeOnlyPrivacy),
            app.Patient.DateOfBirth.Year,
            app.BookingChannel,
            app.PriorityLevel,
            app.PriorityReason,
            app.QueueStage,
            app.RoomId ?? 0,
            app.Room?.RoomNumber ?? "",
            app.Room?.RoomName ?? "",
            app.Doctor?.FullName ?? "Bác sĩ phụ trách",
            tier,
            calledAt,
            recallCount);
    }
}
