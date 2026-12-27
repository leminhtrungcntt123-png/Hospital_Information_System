using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Services;

public partial class DepartmentHeadService : IDepartmentHeadService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly INotificationService? _notificationService;

    public DepartmentHeadService(AppDbContext context, TimeProvider timeProvider, INotificationService? notificationService = null)
    {
        _context = context;
        _timeProvider = timeProvider;
        _notificationService = notificationService;
    }

    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    public async Task<int> ResolveDepartmentIdByAccountIdAsync(int accountId, CancellationToken ct = default)
    {
        var head = await _context.DepartmentHeads
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.AccountId == accountId, ct);

        if (head != null)
        {
            return head.DepartmentId;
        }

        // Fallback: nếu tài khoản là bác sĩ thuộc khoa
        var doctor = await _context.Doctors
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.AccountId == accountId, ct);

        if (doctor != null)
        {
            return doctor.DepartmentId;
        }

        // Fallback: nếu tài khoản là điều dưỡng thuộc khoa
        var nurse = await _context.Nurses
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.AccountId == accountId, ct);

        if (nurse != null && nurse.DepartmentId.HasValue && nurse.DepartmentId.Value > 0)
        {
            return nurse.DepartmentId.Value;
        }

        return 0;
    }

    // 1. Quản lý đề nghị ngoại lệ (Nghỉ phép / Đổi ca)
    public async Task<IReadOnlyList<DepartmentExceptionItemDto>> GetExceptionsAsync(int departmentId, ScheduleExceptionStatus? status = null, CancellationToken ct = default)
    {
        var query = _context.ScheduleExceptions
            .AsNoTracking()
            .Where(e => e.Doctor.DepartmentId == departmentId);

        if (status.HasValue)
        {
            query = query.Where(e => e.Status == status.Value);
        }

        return await query
            .OrderByDescending(e => e.CreatedAt)
            .Select(e => new DepartmentExceptionItemDto(
                e.Id,
                e.DoctorId,
                e.Doctor.FullName,
                e.Date,
                e.Shift,
                e.Type,
                e.Status,
                e.ReplacementDoctorId,
                e.ReplacementDoctor != null ? e.ReplacementDoctor.FullName : null,
                e.Reason ?? "Không ghi rõ",
                e.CreatedAt,
                e.ApprovedByAccount != null ? e.ApprovedByAccount.Username : null,
                e.ApprovedAt,
                0,
                null,
                e.IsUrgent,
                e.IsIncident
            ))
            .ToListAsync(ct);
    }

    public async Task<Result<ExceptionApprovalPreviewDto>> GetExceptionApprovalPreviewAsync(int exceptionId, int departmentId, CancellationToken ct = default)
    {
        var ex = await _context.ScheduleExceptions
            .AsNoTracking()
            .Where(e => e.Id == exceptionId && e.Doctor.DepartmentId == departmentId)
            .Select(e => new { e.Id, e.DoctorId, e.Date, e.Shift })
            .FirstOrDefaultAsync(ct);

        if (ex == null)
        {
            return Result.Failure<ExceptionApprovalPreviewDto>("NOT_FOUND", "Không tìm thấy đề nghị ngoại lệ.");
        }

        var validStatusIds = new[] { 1, 2, 3, 4, 5 };
        var startOfDay = ex.Date.ToDateTime(new TimeOnly(0, 0, 0));
        var endOfDay = ex.Date.ToDateTime(new TimeOnly(23, 59, 59, 999));

        var appQuery = _context.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == ex.DoctorId && validStatusIds.Contains(a.StatusId));

        if (ex.Shift == ExamShift.Morning)
        {
            appQuery = appQuery.Where(a =>
                (a.Slot != null && a.Slot.StartTime >= startOfDay && a.Slot.StartTime <= endOfDay && a.Slot.StartTime.Hour < 12) ||
                (a.SlotId == null && a.CreatedAt >= startOfDay && a.CreatedAt <= endOfDay && a.CreatedAt.Hour < 12));
        }
        else if (ex.Shift == ExamShift.Afternoon)
        {
            appQuery = appQuery.Where(a =>
                (a.Slot != null && a.Slot.StartTime >= startOfDay && a.Slot.StartTime <= endOfDay && a.Slot.StartTime.Hour >= 12) ||
                (a.SlotId == null && a.CreatedAt >= startOfDay && a.CreatedAt <= endOfDay && a.CreatedAt.Hour >= 12));
        }
        else
        {
            appQuery = appQuery.Where(a =>
                (a.Slot != null && a.Slot.StartTime >= startOfDay && a.Slot.StartTime <= endOfDay) ||
                (a.SlotId == null && a.CreatedAt >= startOfDay && a.CreatedAt <= endOfDay));
        }

        var affectedCount = await appQuery.CountAsync(ct);
        var availableReplacements = await ReplacementDoctorHelper.GetAvailableReplacementsAsync(_context, departmentId, ex.DoctorId, ex.Date, ex.Shift, ct);

        return Result.Success(new ExceptionApprovalPreviewDto(affectedCount, availableReplacements));
    }

    public async Task<Result> ApproveExceptionAsync(ApproveExceptionRequest request, CancellationToken ct = default)
    {
        var pendingEmails = new List<(string Email, string Subject, string Body)>();

        var result = await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            pendingEmails.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(11028, 1)", ct);
            }

            var ex = await _context.ScheduleExceptions
                .Include(e => e.Doctor)
                .FirstOrDefaultAsync(e => e.Id == request.ExceptionId, ct);

            if (ex == null)
                return Result.Failure("NOT_FOUND", "Không tìm thấy đề nghị ngoại lệ.");

            var targetDeptId = ex.Doctor?.DepartmentId ?? 0;
            if (targetDeptId <= 0
                || (request.DepartmentId.HasValue && request.DepartmentId.Value > 0 && request.DepartmentId.Value != targetDeptId)
                || !await CanManageDepartmentAsync(request.DepartmentHeadAccountId, targetDeptId, ct))
                return Result.Failure("FORBIDDEN", "Bạn chỉ có thể phê duyệt đề nghị của bác sĩ thuộc khoa mình quản lý.");

            if (ex.Status != ScheduleExceptionStatus.Pending)
                return Result.Failure("INVALID_STATUS", "Chỉ có thể phê duyệt đề nghị đang ở trạng thái chờ duyệt.");

            var today = DateOnly.FromDateTime(LocalNow);
            if (!ex.IsIncident && await IsExceptionPastDueAsync(ex, today, ct))
                return Result.Failure("PAST_DATE", "Đơn đã quá thời điểm bắt đầu ca trực, không thể phê duyệt như đơn thông thường.");

            if (request.ReplacementDoctorId is > 0)
            {
                var repDoc = await _context.Doctors
                    .Include(d => d.Account)
                    .FirstOrDefaultAsync(d => d.Id == request.ReplacementDoctorId.Value
                        && d.DepartmentId == targetDeptId
                        && d.Account.IsActive, ct);
                if (repDoc == null || repDoc.Id == ex.DoctorId)
                    return Result.Failure("INVALID_REPLACEMENT", "Bác sĩ thay thế không hợp lệ hoặc không thuộc khoa.");

                if (await ReplacementDoctorHelper.IsDoctorBusyAsync(_context, repDoc.Id, repDoc.AccountId, ex.Date, ex.Shift, ct))
                    return Result.Failure("REPLACEMENT_BUSY", $"BS. {repDoc.FullName} đã có lịch khám hoặc ca trực trong thời gian này.");

                ex.ReplacementDoctorId = repDoc.Id;
            }

            var now = _timeProvider.GetLocalNow().DateTime;

            ex.Status = ScheduleExceptionStatus.Approved;
            ex.ApprovedBy = request.DepartmentHeadAccountId;
            ex.ApprovedAt = now;

            var startOfDay = ex.Date.ToDateTime(new TimeOnly(0, 0));
            var endOfDay = ex.Date.ToDateTime(new TimeOnly(23, 59, 59));

            var slotsQuery = _context.AppointmentSlots
                .Where(s => s.DoctorId == ex.DoctorId && s.StartTime >= startOfDay && s.StartTime <= endOfDay);

            if (ex.Shift == ExamShift.Morning)
                slotsQuery = slotsQuery.Where(s => s.StartTime.Hour < 12);
            else if (ex.Shift == ExamShift.Afternoon)
                slotsQuery = slotsQuery.Where(s => s.StartTime.Hour >= 12);

            var slots = await slotsQuery.ToListAsync(ct);

            var appointmentsQuery = _context.Appointments
                .Include(a => a.Patient)
                .Include(a => a.BookedByAccount)
                .Where(a => a.DoctorId == ex.DoctorId &&
                            a.Slot != null &&
                            a.Slot.StartTime >= startOfDay &&
                            a.Slot.StartTime <= endOfDay &&
                            (a.StatusId == (int)AppointmentStatusId.Confirmed || a.StatusId == (int)AppointmentStatusId.Pending));

            if (ex.Shift == ExamShift.Morning)
                appointmentsQuery = appointmentsQuery.Where(a => a.Slot!.StartTime.Hour < 12);
            else if (ex.Shift == ExamShift.Afternoon)
                appointmentsQuery = appointmentsQuery.Where(a => a.Slot!.StartTime.Hour >= 12);

            var affectedApps = await appointmentsQuery.ToListAsync(ct);

            // Trường hợp 1: Có bác sĩ thay thế (Đổi ca / Nghỉ có người trực thay)
            if (ex.ReplacementDoctorId.HasValue && ex.ReplacementDoctorId.Value > 0)
            {
                var repDoctorId = ex.ReplacementDoctorId.Value;
                var repDoctor = await _context.Doctors.FirstOrDefaultAsync(d => d.Id == repDoctorId, ct);

                var repExistingSlots = await _context.AppointmentSlots
                    .Where(s => s.DoctorId == repDoctorId && s.StartTime >= startOfDay && s.StartTime <= endOfDay)
                    .ToListAsync(ct);

                var repScheduleRoomId = await _context.DoctorSchedules
                    .AsNoTracking()
                    .Where(s => s.DoctorId == repDoctorId
                        && s.WorkDate == ex.Date
                        && s.Status == DoctorScheduleStatus.Approved
                        && s.RoomId.HasValue
                        && (!ex.Shift.HasValue || s.Shift == ex.Shift.Value))
                    .Select(s => s.RoomId)
                    .FirstOrDefaultAsync(ct);

                var slotMapping = new Dictionary<int, int>();
                var slotRoomMapping = new Dictionary<int, int>();

                foreach (var slot in slots)
                {
                    var existingRepSlot = repExistingSlots.FirstOrDefault(s => s.StartTime == slot.StartTime);
                    if (existingRepSlot != null)
                    {
                        existingRepSlot.Capacity += slot.Capacity;
                        existingRepSlot.BookedCount += slot.BookedCount;
                        existingRepSlot.Status = existingRepSlot.BookedCount >= existingRepSlot.Capacity
                            ? SlotStatus.Full
                            : SlotStatus.Available;
                        existingRepSlot.Version++;

                        slot.BookedCount = 0;
                        slot.Status = SlotStatus.Blocked;
                        slot.Version++;

                        slotMapping[slot.Id] = existingRepSlot.Id;
                        slotRoomMapping[slot.Id] = existingRepSlot.RoomId;
                    }
                    else
                    {
                        slot.DoctorId = repDoctorId;
                        if (repScheduleRoomId.HasValue && repScheduleRoomId.Value > 0)
                        {
                            slot.RoomId = repScheduleRoomId.Value;
                        }
                        slotMapping[slot.Id] = slot.Id;
                        slotRoomMapping[slot.Id] = slot.RoomId;
                    }
                }

                foreach (var app in affectedApps)
                {
                    app.DoctorId = repDoctorId;
                    if (app.SlotId.HasValue)
                    {
                        var oldSlotId = app.SlotId.Value;
                        if (slotMapping.TryGetValue(oldSlotId, out var newSlotId))
                        {
                            app.SlotId = newSlotId;
                        }
                        if (slotRoomMapping.TryGetValue(oldSlotId, out var newRoomId) && newRoomId > 0)
                        {
                            app.RoomId = newRoomId;
                        }
                    }
                    app.UpdatedAt = now;

                    var msgContent = $"Lịch khám của bệnh nhân {app.Patient.FullName} ngày {ex.Date:dd/MM/yyyy} đã được điều phối sang BS. {repDoctor?.FullName ?? "chuyên khoa"}.";
                    if (app.BookedBy.HasValue)
                    {
                        _context.Notifications.Add(new Notification
                        {
                            AccountId = app.BookedBy.Value,
                            AppointmentId = app.Id,
                            Title = "Thay đổi bác sĩ khám",
                            Content = msgContent,
                            CreatedAt = now
                        });
                    }

                    var targetEmail = !string.IsNullOrWhiteSpace(app.ContactEmail) ? app.ContactEmail : app.BookedByAccount?.Email;
                    if (!string.IsNullOrWhiteSpace(targetEmail))
                    {
                        pendingEmails.Add((
                            targetEmail,
                            $"[MediCare] Thay đổi bác sĩ khám {app.AppointmentCode}",
                            $"<p>Xin chào,</p><p>{System.Net.WebUtility.HtmlEncode(msgContent)}</p><p>Mã lịch hẹn: <strong>{System.Net.WebUtility.HtmlEncode(app.AppointmentCode)}</strong></p>"));
                    }
                }
            }
            else
            {
                // Trường hợp 2: Không có bác sĩ thay thế (Nghỉ không người trực thay)
                // Đóng các slot khám của ca
                foreach (var slot in slots)
                {
                    slot.Status = SlotStatus.Blocked;
                }

                // Chuyển các lịch hẹn đã đặt sang trạng thái RescheduleRequired và thông báo in-app
                foreach (var app in affectedApps)
                {
                    var oldStatus = app.StatusId;
                    app.StatusId = (int)AppointmentStatusId.RescheduleRequired;
                    app.UpdatedAt = now;

                    _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
                    {
                        AppointmentId = app.Id,
                        OldStatusId = oldStatus,
                        NewStatusId = (int)AppointmentStatusId.RescheduleRequired,
                        PerformedBy = request.DepartmentHeadAccountId,
                        ChangedAt = now
                    });

                    var cancelMsgContent = $"Bác sĩ phụ trách ngày {ex.Date:dd/MM/yyyy} của bệnh nhân {app.Patient.FullName} có lịch nghỉ đột xuất. Vui lòng chọn lại thời gian hoặc bác sĩ khám.";
                    if (app.BookedBy.HasValue)
                    {
                        _context.Notifications.Add(new Notification
                        {
                            AccountId = app.BookedBy.Value,
                            AppointmentId = app.Id,
                            Title = "Lịch khám cần đặt lại",
                            Content = cancelMsgContent,
                            CreatedAt = now
                        });
                    }

                    var targetEmail = !string.IsNullOrWhiteSpace(app.ContactEmail) ? app.ContactEmail : app.BookedByAccount?.Email;
                    if (!string.IsNullOrWhiteSpace(targetEmail))
                    {
                        pendingEmails.Add((
                            targetEmail,
                            $"[MediCare] Lịch khám {app.AppointmentCode} cần đặt lại",
                            $"<p>Xin chào,</p><p>{System.Net.WebUtility.HtmlEncode(cancelMsgContent)}</p><p>Mã lịch hẹn: <strong>{System.Net.WebUtility.HtmlEncode(app.AppointmentCode)}</strong></p>"));
                    }
                }
            }

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success();
        });

        if (result.IsSuccess && _notificationService != null)
        {
            foreach (var (email, subject, body) in pendingEmails)
            {
                await _notificationService.SendEmailNotificationAsync(email, subject, body, ct);
            }
        }

        return result;
    }

    public async Task<Result> RejectExceptionAsync(RejectExceptionRequest request, CancellationToken ct = default)
    {
        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(11028, 1)", ct);
            }

            var ex = await _context.ScheduleExceptions
                .Include(e => e.Doctor)
                .FirstOrDefaultAsync(e => e.Id == request.ExceptionId, ct);
            if (ex == null)
                return Result.Failure("NOT_FOUND", "Không tìm thấy đề nghị.");

            var targetDeptId = ex.Doctor?.DepartmentId ?? 0;
            if (targetDeptId <= 0
                || (request.DepartmentId.HasValue && request.DepartmentId.Value > 0 && request.DepartmentId.Value != targetDeptId)
                || !await CanManageDepartmentAsync(request.DepartmentHeadAccountId, targetDeptId, ct))
                return Result.Failure("FORBIDDEN", "Bạn chỉ có thể từ chối đề nghị của bác sĩ thuộc khoa mình quản lý.");

            if (ex.Status != ScheduleExceptionStatus.Pending)
                return Result.Failure("INVALID_STATUS", "Chỉ có thể từ chối đề nghị đang ở trạng thái chờ duyệt.");

            var today = DateOnly.FromDateTime(LocalNow);
            if (!ex.IsIncident && await IsExceptionPastDueAsync(ex, today, ct))
                return Result.Failure("PAST_DATE", "Đơn đã quá thời điểm bắt đầu ca trực, không thể từ chối (chỉ xử lý quá hạn thành Expired).");

            ex.Status = ScheduleExceptionStatus.Rejected;
            ex.ApprovedBy = request.DepartmentHeadAccountId;
            ex.ApprovedAt = _timeProvider.GetLocalNow().DateTime;

            if (!string.IsNullOrWhiteSpace(request.RejectReason))
            {
                ex.Reason = (ex.Reason ?? "") + $" [Từ chối: {request.RejectReason.Trim()}]";
            }

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Result.Success();
        });
    }

    // 2. Thiết lập lịch khám mẫu, Đăng ký ca (Shift Bidding) & Phê duyệt / Điều phối
    public async Task<IReadOnlyList<DepartmentScheduleItemDto>> GetSchedulesAsync(int departmentId, int? periodId = null, DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken ct = default)
    {
        var query = _context.DoctorSchedules
            .AsNoTracking()
            .Include(s => s.Doctor)
            .Include(s => s.Room)
            .Include(s => s.ReviewedByAccount)
            .Where(s => s.DepartmentId == departmentId && s.Status != DoctorScheduleStatus.Cancelled);

        if (periodId.HasValue)
        {
            query = query.Where(s => s.PeriodId == periodId.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(s => s.WorkDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(s => s.WorkDate <= toDate.Value);
        }

        return await query
            .OrderBy(s => s.WorkDate)
            .ThenBy(s => s.Shift)
            .ThenBy(s => s.Doctor.FullName)
            .Select(s => new DepartmentScheduleItemDto(
                s.Id,
                s.PeriodId,
                s.DoctorId,
                s.Doctor.FullName,
                s.RoomId,
                s.Room != null ? s.Room.RoomNumber : null,
                s.WorkDate,
                s.Shift,
                s.StartTime,
                s.EndTime,
                s.SlotDurationMinutes,
                s.IsHotShift,
                s.Status,
                s.DoctorNote,
                s.ReallocatedFromId,
                s.ReviewedByAccount != null ? s.ReviewedByAccount.Username : null,
                s.ReviewedAt
            ))
            .ToListAsync(ct);
    }

    public async Task<Result<int>> UpsertDoctorScheduleAsync(UpsertDoctorScheduleRequest request, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        if (request.WorkDate < today)
            return Result.Failure<int>("PAST_DATE", "Không thể thiết lập lịch khám cho ngày trong quá khứ. Chỉ được phép thiết lập từ ngày hiện tại hoặc tương lai.");

        if (request.EndTime <= request.StartTime)
            return Result.Failure<int>("INVALID_TIME", "Giờ kết thúc ca khám phải sau giờ bắt đầu.");

        var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.Id == request.DoctorId, ct);
        if (doctor == null)
            return Result.Failure<int>("NOT_FOUND", "Không tìm thấy bác sĩ.");

        if (request.DepartmentId > 0 && request.DepartmentId != doctor.DepartmentId)
            return Result.Failure<int>("FORBIDDEN", "Bác sĩ không thuộc khoa được chọn.");

        if (!await CanManageDepartmentAsync(request.ActorAccountId, doctor.DepartmentId, ct))
            return Result.Failure<int>("FORBIDDEN", "Bạn không có quyền thiết lập hoặc chỉnh sửa lịch khám của khoa khác.");

        if (request.Status == DoctorScheduleStatus.Approved && !request.RoomId.HasValue)
            return Result.Failure<int>("MISSING_ROOM", "Lịch khám đã duyệt phải có phòng khám. Vui lòng chọn phòng khám trước khi lưu.");

        if (request.RoomId.HasValue)
        {
            var room = await _context.ClinicRooms.FirstOrDefaultAsync(r => r.Id == request.RoomId.Value, ct);
            if (room == null || room.DepartmentId != doctor.DepartmentId)
                return Result.Failure<int>("INVALID_ROOM", "Phòng khám không thuộc khoa của bác sĩ.");
        }

        DoctorSchedule? schedule = null;

        if (request.ScheduleId.HasValue && request.ScheduleId.Value > 0)
        {
            schedule = await _context.DoctorSchedules
                .FirstOrDefaultAsync(s => s.Id == request.ScheduleId.Value, ct);

            if (schedule != null && schedule.DepartmentId != doctor.DepartmentId)
            {
                return Result.Failure<int>("FORBIDDEN", "Không thể chỉnh sửa lịch khám thuộc khoa khác.");
            }
        }

        // Chỉ sửa ca theo mã được chọn. Không biến thao tác thêm trùng thành ghi đè ca cũ.
        if (request.ScheduleId is > 0 && schedule == null)
            return Result.Failure<int>("NOT_FOUND", "Không tìm thấy lịch khám cần sửa.");

        var currentScheduleId = schedule?.Id ?? 0;

        // 1. Kiểm tra trùng phòng khám (uq_room_collision_guard)
        if (request.RoomId.HasValue && request.Status == DoctorScheduleStatus.Approved)
        {
            var roomConflict = await _context.DoctorSchedules
                .Include(s => s.Doctor)
                .Include(s => s.Room)
                .FirstOrDefaultAsync(s => s.RoomId == request.RoomId.Value
                    && s.WorkDate == request.WorkDate
                    && s.Shift == request.Shift
                    && s.Status == DoctorScheduleStatus.Approved
                    && s.Id != currentScheduleId
                    && s.DoctorId != request.DoctorId, ct);

            if (roomConflict != null)
            {
                var shiftName = request.Shift == ExamShift.Morning ? "Ca Sáng (07:30 - 11:30)" : "Ca Chiều (13:00 - 16:30)";
                var roomDisplayName = roomConflict.Room != null
                    ? $"{roomConflict.Room.RoomName} ({roomConflict.Room.RoomNumber})"
                    : $"Phòng khám #{request.RoomId.Value}";
                return Result.Failure<int>("ROOM_COLLISION",
                    $"{roomDisplayName} trong {shiftName} ngày {request.WorkDate:dd/MM/yyyy} đã được xếp cho BS. {roomConflict.Doctor.FullName}. Vui lòng chọn buồng khám khác còn trống!");
            }
        }

        // 2. Kiểm tra trùng ca trực của bác sĩ (uq_doctor_active_shift)
        if (request.Status == DoctorScheduleStatus.Approved || request.Status == DoctorScheduleStatus.Bidding)
        {
            var doctorConflict = await _context.DoctorSchedules
                .FirstOrDefaultAsync(s => s.DoctorId == request.DoctorId
                    && s.WorkDate == request.WorkDate
                    && s.Shift == request.Shift
                    && (s.Status == DoctorScheduleStatus.Approved || s.Status == DoctorScheduleStatus.Bidding)
                    && s.Id != currentScheduleId, ct);

            if (doctorConflict != null)
            {
                var shiftName = request.Shift == ExamShift.Morning ? "Ca Sáng" : "Ca Chiều";
                return Result.Failure<int>("DOCTOR_SHIFT_COLLISION",
                    $"Bác sĩ {doctor.FullName} đã có lịch khám {shiftName} ngày {request.WorkDate:dd/MM/yyyy}.");
            }
        }

        var periodId = request.PeriodId;
        if (!periodId.HasValue || periodId.Value <= 0)
        {
            var matchingPeriod = await _context.SchedulingPeriods
                .FirstOrDefaultAsync(p => (p.DepartmentId == null || p.DepartmentId == doctor.DepartmentId)
                    && p.StartDate <= request.WorkDate && p.EndDate >= request.WorkDate, ct);
            if (matchingPeriod != null)
            {
                periodId = matchingPeriod.Id;
            }
        }

        var pendingScheduleEmails = new List<(string Email, string Subject, string Body)>();

        if (schedule != null)
        {
            var wasApproved = schedule.Status == DoctorScheduleStatus.Approved;
            var changedCritical = schedule.DoctorId != request.DoctorId
                || schedule.RoomId != request.RoomId
                || schedule.WorkDate != request.WorkDate
                || schedule.StartTime != request.StartTime
                || schedule.EndTime != request.EndTime
                || schedule.Status != request.Status;

            if (wasApproved && changedCritical)
            {
                var activeApps = await _context.Appointments
                    .Include(a => a.Patient)
                    .Include(a => a.BookedByAccount)
                    .Include(a => a.Slot)
                    .Where(a => a.Slot != null
                        && a.Slot.ScheduleId == schedule.Id
                        && AppointmentStateMachine.ActiveBookingStatusIds.Contains(a.StatusId))
                    .ToListAsync(ct);

                if (activeApps.Count > 0)
                {
                    if (request.Status is DoctorScheduleStatus.Cancelled or DoctorScheduleStatus.Rejected or DoctorScheduleStatus.Reallocated)
                    {
                        return Result.Failure<int>("SCHEDULE_HAS_APPOINTMENTS",
                            "Ca khám đã có lịch hẹn đang hiệu lực. Vui lòng xử lý nghỉ/đổi ca để điều phối bệnh nhân trước khi hủy.");
                    }

                    if (request.RoomId.HasValue && schedule.RoomId != request.RoomId)
                    {
                        var scheduleSlots = await _context.AppointmentSlots
                            .Where(s => s.ScheduleId == schedule.Id)
                            .ToListAsync(ct);
                        foreach (var s in scheduleSlots)
                        {
                            s.RoomId = request.RoomId.Value;
                        }
                    }

                    var changeMsg = $"Lịch khám ngày {request.WorkDate:dd/MM/yyyy} ({request.StartTime:HH:mm}–{request.EndTime:HH:mm}) với BS. {doctor.FullName} vừa được cập nhật thông tin ca/phòng khám.";
                    foreach (var app in activeApps)
                    {
                        app.DoctorId = request.DoctorId;
                        if (request.RoomId.HasValue)
                        {
                            app.RoomId = request.RoomId.Value;
                        }
                        app.UpdatedAt = LocalNow;

                        if (app.BookedBy.HasValue)
                        {
                            _context.Notifications.Add(new Notification
                            {
                                AccountId = app.BookedBy.Value,
                                AppointmentId = app.Id,
                                Title = "Cập nhật lịch khám",
                                Content = $"{app.Patient.FullName}: {changeMsg}",
                                CreatedAt = LocalNow
                            });
                        }

                        var targetEmail = !string.IsNullOrWhiteSpace(app.ContactEmail) ? app.ContactEmail : app.BookedByAccount?.Email;
                        if (!string.IsNullOrWhiteSpace(targetEmail))
                        {
                            pendingScheduleEmails.Add((
                                targetEmail,
                                $"[MediCare] Cập nhật lịch khám {app.AppointmentCode}",
                                $"<p>Xin chào,</p><p>{System.Net.WebUtility.HtmlEncode(changeMsg)}</p><p>Mã lịch hẹn: <strong>{System.Net.WebUtility.HtmlEncode(app.AppointmentCode)}</strong></p>"));
                        }
                    }
                }
            }

            schedule.PeriodId = periodId ?? schedule.PeriodId;
            schedule.DoctorId = request.DoctorId;
            schedule.DepartmentId = doctor.DepartmentId;
            schedule.RoomId = request.RoomId;
            schedule.WorkDate = request.WorkDate;
            schedule.Shift = request.Shift;
            schedule.StartTime = request.StartTime;
            schedule.EndTime = request.EndTime;
            schedule.SlotDurationMinutes = request.SlotDurationMinutes;
            schedule.Status = request.Status;
            schedule.DoctorNote = request.DoctorNote ?? schedule.DoctorNote;
        }
        else
        {
            schedule = new DoctorSchedule
            {
                PeriodId = periodId,
                DoctorId = request.DoctorId,
                DepartmentId = doctor.DepartmentId,
                RoomId = request.RoomId,
                WorkDate = request.WorkDate,
                Shift = request.Shift,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                SlotDurationMinutes = request.SlotDurationMinutes,
                Status = request.Status,
                DoctorNote = request.DoctorNote,
                CreatedAt = LocalNow
            };
            _context.DoctorSchedules.Add(schedule);
        }

        try
        {
            await _context.SaveChangesAsync(ct);
            if (_notificationService != null && pendingScheduleEmails.Count > 0)
            {
                foreach (var (email, subject, body) in pendingScheduleEmails)
                {
                    await _notificationService.SendEmailNotificationAsync(email, subject, body, ct);
                }
            }
            return Result<int>.Success(schedule.Id);
        }
        catch (DbUpdateException ex)
        {
            if (ex.InnerException is Npgsql.PostgresException pgEx)
            {
                if (pgEx.SqlState == "23505" && pgEx.ConstraintName == "uq_room_collision_guard")
                {
                    return Result.Failure<int>("ROOM_COLLISION",
                        $"Buồng khám đã chọn trong ca khám ngày {request.WorkDate:dd/MM/yyyy} đã có bác sĩ khác làm việc. Vui lòng chọn buồng khám khác.");
                }
                if (pgEx.SqlState == "23505" && pgEx.ConstraintName == "uq_doctor_active_shift")
                {
                    return Result.Failure<int>("DOCTOR_SHIFT_COLLISION",
                        $"Bác sĩ {doctor.FullName} đã có ca làm việc trong ca khám ngày {request.WorkDate:dd/MM/yyyy}.");
                }
                if (pgEx.ConstraintName == "ck_approved_requires_room")
                {
                    return Result.Failure<int>("MISSING_ROOM",
                        "Lịch khám đã duyệt phải có phòng khám. Vui lòng chọn phòng khám trước khi lưu.");
                }
            }
            return Result.Failure<int>("DB_UPDATE_ERROR", "Lỗi lưu lịch khám: " + (ex.InnerException?.Message ?? ex.Message));
        }
    }

    public async Task<ScheduleCancelImpactDto> GetScheduleCancelImpactAsync(int scheduleId, CancellationToken ct = default)
    {
        var slotIds = await _context.AppointmentSlots
            .AsNoTracking()
            .Where(s => s.ScheduleId == scheduleId)
            .Select(s => s.Id)
            .ToListAsync(ct);

        if (slotIds.Count == 0)
        {
            return new ScheduleCancelImpactDto(true, 0, 0, null);
        }

        var ongoingStatuses = new[] { 3, 4, 5, 6 }; // CheckedIn, ReadyForDoctor, InProgress, Completed
        var ongoingCount = await _context.Appointments
            .AsNoTracking()
            .CountAsync(a => a.SlotId.HasValue && slotIds.Contains(a.SlotId.Value) && ongoingStatuses.Contains(a.StatusId), ct);

        if (ongoingCount > 0)
        {
            return new ScheduleCancelImpactDto(false, 0, ongoingCount,
                "Không thể hủy ca làm việc vì đã có bệnh nhân tiếp đón, đang khám hoặc đã hoàn tất khám trong ca này.");
        }

        var pendingOrConfirmedCount = await _context.Appointments
            .AsNoTracking()
            .CountAsync(a => a.SlotId.HasValue && slotIds.Contains(a.SlotId.Value) && (a.StatusId == 1 || a.StatusId == 2), ct);

        return new ScheduleCancelImpactDto(true, pendingOrConfirmedCount, 0, null);
    }

    public async Task<Result> DeleteDoctorScheduleAsync(int scheduleId, int departmentId, int? cancelledByAccountId = null, CancellationToken ct = default)
    {
        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var tx = await _context.Database.BeginTransactionAsync(ct);
            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(11028, 1)", ct);
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM doctor_schedules WHERE id = {scheduleId} FOR UPDATE", ct);
            }

            var schedule = await _context.DoctorSchedules
                .Include(s => s.Doctor)
                .FirstOrDefaultAsync(s => s.Id == scheduleId, ct);

            if (schedule == null)
                return Result.Failure("NOT_FOUND", "Không tìm thấy lịch khám.");

            if (schedule.DepartmentId != departmentId
                || !cancelledByAccountId.HasValue
                || !await CanManageDepartmentAsync(cancelledByAccountId.Value, schedule.DepartmentId, ct))
                return Result.Failure("FORBIDDEN", "Bạn chỉ có thể hủy lịch khám thuộc khoa của mình.");

            if (schedule.Status == DoctorScheduleStatus.Cancelled)
                return Result.Failure("ALREADY_CANCELLED", "Ca khám này đã được hủy trước đó.");

            var slotIds = await _context.AppointmentSlots
                .Where(s => s.ScheduleId == scheduleId)
                .Select(s => s.Id)
                .ToListAsync(ct);

            // 1. Kiểm tra điều kiện an toàn SAU KHI khóa lịch:
            // Nếu ca khám đã có lịch hẹn ở trạng thái đang tiếp đón/khám/hoàn tất/bỏ qua lượt
            var ongoingStatuses = new[]
            {
                (int)AppointmentStatusId.CheckedIn,
                (int)AppointmentStatusId.ReadyForDoctor,
                (int)AppointmentStatusId.InProgress,
                (int)AppointmentStatusId.Completed,
                (int)AppointmentStatusId.Skipped
            };
            var hasOngoing = await _context.Appointments
                .AnyAsync(a => a.SlotId.HasValue && slotIds.Contains(a.SlotId.Value) && ongoingStatuses.Contains(a.StatusId), ct);

            if (hasOngoing)
            {
                return Result.Failure("CANNOT_CANCEL_ONGOING",
                    "Không thể hủy ca làm việc vì đã có bệnh nhân tiếp đón, đang khám hoặc đã hoàn tất khám trong ca này.");
            }

            var now = _timeProvider.GetLocalNow().DateTime;

            // BƯỚC 1: Chỉ chuyển lịch hẹn đang Pending/Confirmed thuộc các slot của schedule_id này
            var affectedAppointments = await _context.Appointments
                .Where(a => a.SlotId.HasValue
                    && slotIds.Contains(a.SlotId.Value)
                    && (a.StatusId == (int)AppointmentStatusId.Pending || a.StatusId == (int)AppointmentStatusId.Confirmed))
                .ToListAsync(ct);

            foreach (var app in affectedAppointments)
            {
                var oldStatusId = app.StatusId;

                // Cập nhật status_id = 10 (RESCHEDULE_REQUIRED), slot_id = null, room_id = null
                app.StatusId = (int)AppointmentStatusId.RescheduleRequired;
                app.SlotId = null;
                app.RoomId = null;
                app.UpdatedAt = now;

                // Lưu vết vào appointment_status_history
                _context.AppointmentStatusHistories.Add(new AppointmentStatusHistory
                {
                    AppointmentId = app.Id,
                    OldStatusId = oldStatusId,
                    NewStatusId = (int)AppointmentStatusId.RescheduleRequired,
                    PerformedBy = cancelledByAccountId,
                    ChangedAt = now
                });

                // Tạo thông báo trong notifications gửi cho booked_by
                if (app.BookedBy.HasValue && app.BookedBy.Value > 0)
                {
                    _context.Notifications.Add(new Notification
                    {
                        AccountId = app.BookedBy.Value,
                        AppointmentId = app.Id,
                        Title = "Lịch khám cần đặt lại",
                        Content = $"Lịch khám mã {app.AppointmentCode} ngày {schedule.WorkDate:dd/MM/yyyy} ({schedule.Doctor?.FullName ?? "Bác sĩ"}) đã bị hủy do thay đổi lịch làm việc. Vui lòng chọn lại thời gian khám mới.",
                        IsRead = false,
                        CreatedAt = now
                    });
                }
            }

            // Ghi nhận cập nhật Bước 1 để tháo toàn bộ slot_id khỏi bảng appointments
            await _context.SaveChangesAsync(ct);

            // BƯỚC 2: Xóa các slot không còn lịch hẹn tham chiếu; giữ slot lịch sử (Cancelled/Expired/NoShow) ở trạng thái Blocked.
            var slotsToProcess = await _context.AppointmentSlots
                .Where(s => s.ScheduleId == scheduleId)
                .ToListAsync(ct);

            if (slotsToProcess.Count > 0)
            {
                var referencedSlotIds = await _context.Appointments
                    .Where(a => a.SlotId.HasValue && slotIds.Contains(a.SlotId.Value))
                    .Select(a => a.SlotId!.Value)
                    .Distinct()
                    .ToHashSetAsync(ct);

                var unreferenced = slotsToProcess.Where(s => !referencedSlotIds.Contains(s.Id)).ToList();
                var referenced = slotsToProcess.Where(s => referencedSlotIds.Contains(s.Id)).ToList();

                if (unreferenced.Count > 0)
                {
                    _context.AppointmentSlots.RemoveRange(unreferenced);
                }
                foreach (var s in referenced)
                {
                    s.BookedCount = 0;
                    s.Status = SlotStatus.Blocked;
                    s.Version++;
                }

                await _context.SaveChangesAsync(ct);
            }

            // BƯỚC 3: Cập nhật doctor_schedules (Không xóa vật lý, cập nhật status = 'CANCELLED')
            schedule.Status = DoctorScheduleStatus.Cancelled;
            await _context.SaveChangesAsync(ct);

            await tx.CommitAsync(ct);

            return Result.Success();
        });
    }

    // 3. Phân công ca trực đêm nhân sự
    public async Task<IReadOnlyList<DepartmentDutyShiftDto>> GetDutyShiftsAsync(int departmentId, CancellationToken ct = default)
    {
        return await _context.DutyShifts
            .AsNoTracking()
            .Include(d => d.Account)
                .ThenInclude(a => a.Role)
            .Include(d => d.Account.Doctor)
            .Include(d => d.Account.Nurse)
            .Include(d => d.AssignedByAccount)
                .ThenInclude(a => a!.DepartmentHead)
            .Where(d => d.DepartmentId == departmentId)
            .OrderByDescending(d => d.StartTime)
            .Select(d => new DepartmentDutyShiftDto(
                d.Id,
                d.AccountId,
                d.Account.Doctor != null ? d.Account.Doctor.FullName : (d.Account.Nurse != null ? d.Account.Nurse.FullName : d.Account.Username),
                d.Account.Role.Name,
                d.StartTime,
                d.EndTime,
                d.Note,
                d.AssignedByAccount != null ? (d.AssignedByAccount.DepartmentHead != null ? d.AssignedByAccount.DepartmentHead.FullName : d.AssignedByAccount.Username) : null
            ))
            .ToListAsync(ct);
    }

    public async Task<Result<int>> AssignDutyShiftAsync(AssignDutyShiftRequest request, CancellationToken ct = default)
    {
        if (!await CanManageDepartmentAsync(request.AssignedByAccountId, request.DepartmentId, ct))
            return Result.Failure<int>("FORBIDDEN", "Bạn không có quyền phân công trực đêm cho khoa khác.");

        var now = _timeProvider.GetLocalNow().DateTime;
        if (request.StartTime < now)
            return Result.Failure<int>("PAST_TIME", "Không thể phân công ca trực trong quá khứ. Vui lòng chọn thời gian từ hiện tại hoặc tương lai.");

        if (request.EndTime <= request.StartTime)
            return Result.Failure<int>("INVALID_TIME", "Giờ kết thúc ca trực phải sau giờ bắt đầu.");

        bool staffInDepartment = await _context.Doctors.AsNoTracking().AnyAsync(d => d.AccountId == request.AccountId && d.DepartmentId == request.DepartmentId, ct)
            || await _context.Nurses.AsNoTracking().AnyAsync(n => n.AccountId == request.AccountId && n.DepartmentId == request.DepartmentId, ct)
            || await _context.DepartmentHeads.AsNoTracking().AnyAsync(h => h.AccountId == request.AccountId && h.DepartmentId == request.DepartmentId, ct);
        if (!staffInDepartment)
            return Result.Failure<int>("FORBIDDEN", "Nhân sự được phân công trực không thuộc khoa này.");

        // Kiểm tra nhân sự đã có ca trực trong đêm/khoảng thời gian này chưa
        bool hasConflict = await _context.DutyShifts
            .AnyAsync(d => d.AccountId == request.AccountId &&
                           ((d.StartTime < request.EndTime && d.EndTime > request.StartTime) ||
                            (d.StartTime.Date == request.StartTime.Date)), ct);

        if (hasConflict)
        {
            return Result.Failure<int>("DUPLICATE_DUTY", "Nhân sự này đã có ca trực trong đêm/ngày này rồi. Không được phép phân công trùng ca.");
        }

        var duty = new DutyShift
        {
            AccountId = request.AccountId,
            DepartmentId = request.DepartmentId,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Note = string.IsNullOrWhiteSpace(request.Note) ? "Trực đêm tại khoa" : request.Note.Trim(),
            AssignedBy = request.AssignedByAccountId,
            CreatedAt = now
        };

        _context.DutyShifts.Add(duty);
        await _context.SaveChangesAsync(ct);
        return Result<int>.Success(duty.Id);
    }

    public async Task<Result> DeleteDutyShiftAsync(int dutyShiftId, int departmentId, int actorAccountId = 0, CancellationToken ct = default)
    {
        var duty = await _context.DutyShifts.FirstOrDefaultAsync(d => d.Id == dutyShiftId, ct);
        if (duty == null)
            return Result.Failure("NOT_FOUND", "Không tìm thấy ca trực.");

        if (duty.DepartmentId != departmentId || !await CanManageDepartmentAsync(actorAccountId, duty.DepartmentId, ct))
            return Result.Failure("FORBIDDEN", "Bạn chỉ có thể xóa ca trực thuộc khoa của mình.");

        _context.DutyShifts.Remove(duty);
        await _context.SaveChangesAsync(ct);
        return Result.Success();
    }

    // 4. Giám sát bệnh án trong khoa
    public async Task<IReadOnlyList<DepartmentMedicalRecordDto>> GetMedicalRecordsAsync(int departmentId, int viewerAccountId, string? ipAddress = null, CancellationToken ct = default)
    {
        if (departmentId <= 0 || viewerAccountId <= 0)
        {
            return Array.Empty<DepartmentMedicalRecordDto>();
        }

        var viewerAccount = await _context.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == viewerAccountId && a.IsActive, ct);
        if (viewerAccount is null)
        {
            return Array.Empty<DepartmentMedicalRecordDto>();
        }

        var viewerRole = (RoleId)viewerAccount.RoleId;
        var now = _timeProvider.GetLocalNow().DateTime;

        bool canReadRequestedDepartment = false;
        if (viewerRole == RoleId.Admin)
        {
            canReadRequestedDepartment = true;
        }
        else if (viewerRole == RoleId.DepartmentHead)
        {
            var headDeptId = await _context.DepartmentHeads
                .AsNoTracking()
                .Where(h => h.AccountId == viewerAccountId)
                .Select(h => (int?)h.DepartmentId)
                .FirstOrDefaultAsync(ct);
            canReadRequestedDepartment = headDeptId.HasValue && headDeptId.Value == departmentId;
        }
        else if (viewerRole == RoleId.Doctor)
        {
            var doctorDeptId = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.AccountId == viewerAccountId)
                .Select(d => (int?)d.DepartmentId)
                .FirstOrDefaultAsync(ct);
            canReadRequestedDepartment = doctorDeptId.HasValue && doctorDeptId.Value == departmentId;
        }

        if (!canReadRequestedDepartment)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = viewerAccountId,
                Action = "VIEW_RECORD_DENIED",
                EntityName = nameof(Department),
                EntityId = departmentId,
                IsSuccess = false,
                Severity = "WARNING",
                OccurredAt = now,
                IpAddress = ipAddress,
                Details = "Từ chối truy cập bệnh án ngoài phạm vi khoa phụ trách."
            });
            await _context.SaveChangesAsync(ct);
            return Array.Empty<DepartmentMedicalRecordDto>();
        }

        var department = await _context.Departments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        if (department is null || department.DepartmentType == DepartmentType.Paraclinical)
        {
            // Khoa CLS không có quyền xem bệnh án lâm sàng đầy đủ của các khoa khác;
            // việc tiếp nhận & trả kết quả CLS được xử lý riêng trên màn chuyên biệt ParaclinicalPage.
            return Array.Empty<DepartmentMedicalRecordDto>();
        }

        var outpatientRecords = await _context.MedicalRecords
            .AsNoTracking()
            .Include(r => r.Doctor)
            .Include(r => r.Appointment)
                .ThenInclude(a => a.Patient)
            .Include(r => r.SurgeryRecords)
            .Where(r => r.Doctor.DepartmentId == departmentId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new DepartmentMedicalRecordDto(
                r.Id,
                r.AppointmentId,
                r.Appointment.AppointmentCode,
                r.Appointment.Patient.FullName,
                DateTime.Today.Year - r.Appointment.Patient.DateOfBirth.Year,
                r.Appointment.Patient.Gender == Gender.Male ? "Nam" : "Nữ",
                r.Doctor.FullName,
                r.CreatedAt,
                r.PrimaryDiagnosisCode ?? "—",
                r.PrimaryDiagnosisDesc ?? "—",
                r.Conclusion ?? "Đã hoàn thành",
                r.ClinicalExamination,
                r.Symptoms,
                "Ngoại trú",
                r.IsEmergency,
                r.EmergencyTriageLevel,
                r.EmergencyIntervention,
                r.EmergencyOutcome,
                r.SurgeryRecords.Count()
            ))
            .ToListAsync(ct);

        var rawInpatientRecords = await _context.InpatientRecords
            .AsNoTracking()
            .Include(r => r.Doctor)
            .Include(r => r.Admission)
                .ThenInclude(a => a.Patient)
            .Where(r => r.Admission.DepartmentId == departmentId)
            .ToListAsync(ct);

        // Nhóm hiển thị 1 dòng/đợt nội trú (AdmissionId) để tránh lặp dòng trên bảng giám sát,
        // đồng thời bảo toàn đầy đủ lịch sử từng tờ điều trị trong chi tiết.
        var inpatientRecords = rawInpatientRecords
            .GroupBy(r => r.AdmissionId)
            .Select(group =>
            {
                var ordered = group
                    .OrderByDescending(r => r.ExamDateTime)
                    .ThenByDescending(r => r.Id)
                    .ToList();
                var latest = ordered[0];
                var baseConclusion = latest.TreatmentPlan
                    ?? (latest.Admission.Status == InpatientAdmissionStatus.Discharged ? "Đã xuất viện" : "Đang điều trị nội trú");
                var conclusionWithCount = ordered.Count > 1
                    ? $"{baseConclusion} ({ordered.Count} tờ điều trị)"
                    : baseConclusion;

                var combinedClinical = ordered.Count > 1
                    ? string.Join(Environment.NewLine + Environment.NewLine, ordered.Select((r, idx) =>
                        $"[Tờ #{r.Id} — {r.ExamDateTime:dd/MM/yyyy HH:mm} — {r.Doctor.FullName}] " +
                        $"CĐ: {r.PrimaryDiagnosisCode ?? "—"} {r.PrimaryDiagnosisDesc ?? latest.Admission.InitialDiagnosis} | " +
                        $"Khám: {r.ClinicalExamination ?? "—"} | Diễn biến: {r.ProgressNotes ?? "—"} | Y lệnh: {r.TreatmentPlan ?? "—"}"))
                    : latest.ClinicalExamination;

                var combinedSymptoms = ordered.Count > 1
                    ? string.Join(Environment.NewLine, ordered.Select(r =>
                        $"[Tờ #{r.Id} — {r.ExamDateTime:dd/MM/yyyy HH:mm}] {r.Symptoms ?? "—"}"))
                    : latest.Symptoms;

                return new DepartmentMedicalRecordDto(
                    latest.Id,
                    latest.AdmissionId,
                    latest.Admission.AdmissionCode,
                    latest.Admission.Patient.FullName,
                    DateTime.Today.Year - latest.Admission.Patient.DateOfBirth.Year,
                    latest.Admission.Patient.Gender == Gender.Male ? "Nam" : "Nữ",
                    latest.Doctor.FullName,
                    latest.ExamDateTime != default ? latest.ExamDateTime : latest.RecordedAt,
                    latest.PrimaryDiagnosisCode ?? "—",
                    latest.PrimaryDiagnosisDesc ?? latest.Admission.InitialDiagnosis,
                    conclusionWithCount,
                    combinedClinical,
                    combinedSymptoms,
                    "Nội trú"
                );
            })
            .ToList();

        var records = outpatientRecords
            .Concat(inpatientRecords)
            .OrderByDescending(r => r.CreatedAt)
            .ToList();

        // Ghi AccessLog cho hành vi Trưởng khoa/Bác sĩ xem bệnh án khoa
        _context.AccessLogs.Add(new AccessLog
        {
            AccountId = viewerAccountId,
            Action = "VIEW_RECORD",
            EntityName = nameof(Department),
            EntityId = departmentId,
            IsSuccess = true,
            Severity = "INFO",
            OccurredAt = now,
            IpAddress = ipAddress,
            Details = $"Xem {records.Count} hồ sơ bệnh án khoa {department.Name}"
        });
        await _context.SaveChangesAsync(ct);

        return records;
    }

    // 5. Tổng quan vận hành khoa
    public async Task<DepartmentOverviewDto> GetDepartmentOverviewAsync(int departmentId, CancellationToken ct = default)
    {
        var dept = await _context.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == departmentId, ct);
        var deptName = dept?.Name ?? "Khoa chuyên môn";

        var totalDoctors = await _context.Doctors.CountAsync(d => d.DepartmentId == departmentId, ct);
        var totalRooms = await _context.ClinicRooms.CountAsync(r => r.DepartmentId == departmentId, ct);
        var pendingExceptions = await _context.ScheduleExceptions
            .CountAsync(e => e.Doctor.DepartmentId == departmentId && e.Status == ScheduleExceptionStatus.Pending, ct);

        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        var startOfDay = today.ToDateTime(new TimeOnly(0, 0));
        var endOfDay = today.ToDateTime(new TimeOnly(23, 59, 59));

        var todayApps = await _context.Appointments
            .AsNoTracking()
            .Include(a => a.Patient)
            .Include(a => a.Doctor)
            .Include(a => a.Room)
            .Include(a => a.VitalSigns)
            .Include(a => a.Slot)
            .Where(a => (a.DepartmentId == departmentId || (a.Doctor != null && a.Doctor.DepartmentId == departmentId))
                        && ((a.Slot != null && a.Slot.StartTime >= startOfDay && a.Slot.StartTime <= endOfDay)
                            || (a.CheckedInAt.HasValue && a.CheckedInAt.Value >= startOfDay && a.CheckedInAt.Value <= endOfDay)
                            || (a.CreatedAt >= startOfDay && a.CreatedAt <= endOfDay)))
            .ToListAsync(ct);

        var totalToday = todayApps.Count;
        var completed = todayApps.Count(a => a.StatusId == (int)AppointmentStatusId.Completed);
        var inProgress = todayApps.Count(a => a.StatusId == (int)AppointmentStatusId.InProgress || a.StatusId == (int)AppointmentStatusId.ReadyForDoctor);
        var waitingReception = todayApps.Count(a => a.StatusId == (int)AppointmentStatusId.Confirmed || a.StatusId == (int)AppointmentStatusId.Pending);
        var needVitalSigns = todayApps.Count(a => a.StatusId == (int)AppointmentStatusId.CheckedIn && (a.VitalSigns == null || !a.VitalSigns.SystolicBp.HasValue));

        var todayAppIds = todayApps.Select(a => a.Id).ToList();
        var unpaidInvoices = await _context.Invoices
            .AsNoTracking()
            .Where(i => todayAppIds.Contains(i.AppointmentId) && i.Status != InvoiceStatus.Paid)
            .ToListAsync(ct);
        var unpaidCount = unpaidInvoices.Count;
        var unpaidAmount = unpaidInvoices.Sum(i => i.PatientAmount);

        var activeQueue = todayApps
            .Where(a => a.StatusId == (int)AppointmentStatusId.ReadyForDoctor ||
                        a.StatusId == (int)AppointmentStatusId.CheckedIn ||
                        a.StatusId == (int)AppointmentStatusId.InProgress ||
                        a.StatusId == (int)AppointmentStatusId.Confirmed)
            .OrderByDescending(a => a.PriorityLevel)
            .ThenBy(a => a.QueueSequence ?? int.MaxValue)
            .ThenBy(a => a.CheckedInAt ?? a.CreatedAt)
            .Select(a => new DepartmentQueueItemDto(
                a.Id,
                a.AppointmentCode,
                a.Patient.FullName,
                LocalNow.Year - a.Patient.DateOfBirth.Year,
                a.Patient.Gender == Gender.Male ? "Nam" : "Nữ",
                a.QueueNumber ?? "—",
                a.StatusId,
                a.StatusId == (int)AppointmentStatusId.ReadyForDoctor ? "Chờ bác sĩ" :
                a.StatusId == (int)AppointmentStatusId.InProgress ? "Đang khám" :
                a.StatusId == (int)AppointmentStatusId.CheckedIn ? "Đã tiếp nhận" :
                a.StatusId == (int)AppointmentStatusId.Confirmed ? "Đã đặt hẹn" : "Chờ xử lý",
                a.Room != null ? a.Room.RoomNumber : (a.Slot != null && a.Slot.Room != null ? a.Slot.Room.RoomNumber : "P.201"),
                a.Doctor != null ? a.Doctor.FullName : "BS. Chuyên khoa",
                a.Slot != null ? a.Slot.StartTime : (a.CheckedInAt ?? a.CreatedAt),
                a.Reason ?? "Khám chuyên khoa theo hẹn"
            ))
            .ToList();

        return new DepartmentOverviewDto(
            departmentId,
            deptName,
            totalDoctors,
            totalRooms,
            pendingExceptions,
            totalToday,
            completed,
            inProgress,
            waitingReception,
            needVitalSigns,
            unpaidCount,
            unpaidAmount,
            activeQueue
        );
    }

    // 6. Danh mục phụ trợ
    public async Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsInDepartmentAsync(int departmentId, CancellationToken ct = default)
    {
        var query = _context.Doctors
            .AsNoTracking();

        if (departmentId > 0)
        {
            query = query.Where(d => d.DepartmentId == departmentId);
        }

        return await query
            .OrderBy(d => d.FullName)
            .Select(d => new DoctorListItemDto(d.Id, d.FullName, d.Specialty ?? "Chuyên khoa", d.Department.Name, d.LicenseNumber ?? "", d.AccountId))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<StaffListItemDto>> GetStaffInDepartmentAsync(int departmentId, CancellationToken ct = default)
    {
        // Lấy danh sách account là trưởng khoa, bác sĩ hoặc y tá thuộc khoa
        var headAccountIds = await _context.DepartmentHeads
            .Where(h => h.DepartmentId == departmentId)
            .Select(h => h.AccountId)
            .ToListAsync(ct);

        var doctorAccountIds = await _context.Doctors
            .Where(d => d.DepartmentId == departmentId)
            .Select(d => d.AccountId)
            .ToListAsync(ct);

        var nurseAccountIds = await _context.Nurses
            .Where(n => n.DepartmentId == departmentId)
            .Select(n => n.AccountId)
            .ToListAsync(ct);

        var allAccountIds = headAccountIds.Concat(doctorAccountIds).Concat(nurseAccountIds).Distinct().ToList();

        return await _context.Accounts
            .AsNoTracking()
            .Include(a => a.Role)
            .Include(a => a.Doctor)
            .Include(a => a.DepartmentHead)
            .Include(a => a.Nurse)
            .Where(a => allAccountIds.Contains(a.Id))
            .OrderBy(a => a.Username)
            .Select(a => new StaffListItemDto(
                a.Id,
                a.Username,
                a.Doctor != null ? a.Doctor.FullName : (a.DepartmentHead != null ? a.DepartmentHead.FullName : (a.Nurse != null ? a.Nurse.FullName : a.Username)),
                a.Role.Name,
                a.Role.Code,
                a.IsActive
            ))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ClinicRoomDto>> GetRoomsInDepartmentAsync(int departmentId, CancellationToken ct = default)
    {
        return await _context.ClinicRooms
            .AsNoTracking()
            .Where(r => r.DepartmentId == departmentId && r.IsActive)
            .OrderBy(r => r.RoomNumber)
            .Select(r => new ClinicRoomDto(r.Id, r.DepartmentId, r.RoomName, r.RoomNumber))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DepartmentPatientListItemDto>> GetPatientsAsync(int? departmentId = null, int viewerAccountId = 0, CancellationToken ct = default)
    {
        int? effectiveDepartmentId = departmentId;
        if (viewerAccountId > 0)
        {
            var viewerAccount = await _context.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == viewerAccountId && a.IsActive, ct);
            if (viewerAccount is null)
            {
                return Array.Empty<DepartmentPatientListItemDto>();
            }

            var role = (RoleId)viewerAccount.RoleId;
            if (role != RoleId.Admin)
            {
                int? viewerDeptId = role switch
                {
                    RoleId.DepartmentHead => await _context.DepartmentHeads.AsNoTracking()
                        .Where(h => h.AccountId == viewerAccountId)
                        .Select(h => (int?)h.DepartmentId)
                        .FirstOrDefaultAsync(ct),
                    RoleId.Doctor => await _context.Doctors.AsNoTracking()
                        .Where(d => d.AccountId == viewerAccountId)
                        .Select(d => (int?)d.DepartmentId)
                        .FirstOrDefaultAsync(ct),
                    _ => null
                };

                if (!viewerDeptId.HasValue || viewerDeptId.Value <= 0)
                {
                    return Array.Empty<DepartmentPatientListItemDto>();
                }

                if (effectiveDepartmentId.HasValue && effectiveDepartmentId.Value > 0 && effectiveDepartmentId.Value != viewerDeptId.Value)
                {
                    return Array.Empty<DepartmentPatientListItemDto>();
                }

                effectiveDepartmentId = viewerDeptId.Value;
            }
        }

        var query = _context.Patients.AsNoTracking();
        if (effectiveDepartmentId.HasValue && effectiveDepartmentId.Value > 0)
        {
            var deptType = await _context.Departments
                .AsNoTracking()
                .Where(d => d.Id == effectiveDepartmentId.Value)
                .Select(d => (DepartmentType?)d.DepartmentType)
                .FirstOrDefaultAsync(ct);
            if (!deptType.HasValue || deptType.Value == DepartmentType.Paraclinical)
            {
                return Array.Empty<DepartmentPatientListItemDto>();
            }

            int deptId = effectiveDepartmentId.Value;
            query = query.Where(p => p.Appointments.Any(a =>
                !a.AppointmentCode.StartsWith("DEP-")
                && (a.DepartmentId == deptId
                    || (a.DepartmentId == null && a.Doctor != null && a.Doctor.DepartmentId == deptId))));
        }

        var today = DateOnly.FromDateTime(LocalNow);
        return await query
            .OrderBy(p => p.FullName)
            .Select(p => new DepartmentPatientListItemDto(
                p.Id,
                $"BN{p.Id:D4}",
                p.FullName,
                p.Gender == Gender.Male ? "Nam" : p.Gender == Gender.Female ? "Nữ" : "Khác",
                p.DateOfBirth,
                today.Year - p.DateOfBirth.Year - (today < new DateOnly(today.Year, p.DateOfBirth.Month, p.DateOfBirth.Day) ? 1 : 0),
                p.PhoneNumber,
                p.Address
            ))
            .ToListAsync(ct);
    }

    private async Task<bool> IsExceptionPastDueAsync(ScheduleException ex, DateOnly today, CancellationToken ct)
    {
        if (ex.Date < today)
            return true;

        TimeOnly? shiftStart = null;
        if (ex.ScheduleId.HasValue)
        {
            shiftStart = await _context.DoctorSchedules
                .AsNoTracking()
                .Where(s => s.Id == ex.ScheduleId.Value)
                .Select(s => (TimeOnly?)s.StartTime)
                .FirstOrDefaultAsync(ct);
        }
        else if (ex.Shift.HasValue)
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

        return shiftStart.HasValue && ex.Date.ToDateTime(shiftStart.Value) <= LocalNow;
    }
}
