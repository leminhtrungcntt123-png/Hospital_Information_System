using System.Data;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Services;

public partial class ScheduleChangeService
{
    private DateTime Now => DateTime.SpecifyKind(clock.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    public async Task<IReadOnlyList<ScheduleRequestRow>> GetRequestsAsync(int actorId, CancellationToken ct = default)
    {
        await AdminRules.RequireAdminAsync(db, actorId, ct);
        var requests = await db.ScheduleExceptions.AsNoTracking()
            .Include(request => request.Doctor).ThenInclude(doctor => doctor.Department)
            .Include(request => request.ReplacementDoctor)
            .OrderBy(request => request.Status != ScheduleExceptionStatus.Pending)
            .ThenByDescending(request => request.Date)
            .Take(200).ToListAsync(ct);

        static ReplacementDoctorHelper.RequestKey Key(ScheduleException r) =>
            new(r.Doctor.DepartmentId, r.DoctorId, r.Date, r.Shift);

        var keys = requests.Where(r => r.Status == ScheduleExceptionStatus.Pending)
            .Select(Key).Distinct().ToArray();
        var available = await ReplacementDoctorHelper.GetAvailableReplacementsAsync(db, keys, ct);
        var rows = new List<ScheduleRequestRow>(requests.Count);
        foreach (var request in requests)
        {
            IReadOnlyList<AdminOption> replacements = request.Status == ScheduleExceptionStatus.Pending
                ? available[Key(request)]
                : [];

            rows.Add(new ScheduleRequestRow(
                request.Id, request.Doctor.FullName, request.Doctor.Department.Name,
                request.Date, ShiftName(request.Shift), TypeName(request.Type), request.Reason,
                request.Status.ToString(), request.ReplacementDoctor?.FullName,
                request.Status == ScheduleExceptionStatus.Pending && StartOfChange(request) > Now,
                request.Status == ScheduleExceptionStatus.Pending,
                replacements,
                request.ApprovedAt,
                request.Doctor.DepartmentId));
        }

        return rows;
    }

    public async Task<ScheduleDecisionResult> ReviewAsync(
        int actorId, ScheduleDecisionRequest request, CancellationToken ct = default)
    {
        var pendingEmails = new List<(string Email, string Subject, string Body)>();

        var result = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            pendingEmails.Clear();
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await AdminRules.RequireAdminAsync(db, actorId, ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(11028, 1)", ct);

            var change = await db.ScheduleExceptions.Include(change => change.Doctor)
                .SingleOrDefaultAsync(change => change.Id == request.ExceptionId, ct);
            AdminRules.Require(change != null, "Không tìm thấy đề nghị nghỉ/đổi ca.");
            if (change == null) throw new InvalidOperationException();
            AdminRules.Require(request.DepartmentId is > 0 && change.Doctor.DepartmentId == request.DepartmentId.Value,
                "Đề nghị này không thuộc khoa bạn đang chọn.");
            AdminRules.Require(change.Status == ScheduleExceptionStatus.Pending, "Đề nghị đã được xử lý; hãy tải lại danh sách.");

            var decision = new ScheduleDecisionResult(0, 0, 0);

            if (request.Approve)
            {
                if (!change.IsIncident)
                    AdminRules.Require(StartOfChange(change) > Now, "Không thay đổi ca đã bắt đầu hoặc đã qua.");
                AdminRules.Require(!await db.ScheduleExceptions.AnyAsync(other => other.Id != change.Id
                    && other.DoctorId == change.DoctorId && other.Date == change.Date
                    && other.Status == ScheduleExceptionStatus.Approved
                    && (other.Shift == null || change.Shift == null || other.Shift == change.Shift), ct),
                    "Ca này đã có điều chỉnh được duyệt.");
                var replacementId = request.ReplacementDoctorId ?? change.ReplacementDoctorId;
                if (replacementId.HasValue)
                {
                    var repDoctor = await db.Doctors.AsNoTracking()
                        .Include(d => d.Account)
                        .FirstOrDefaultAsync(doctor => doctor.Id == replacementId
                            && doctor.DepartmentId == change.Doctor.DepartmentId && doctor.Account.IsActive, ct);
                    AdminRules.Require(replacementId != change.DoctorId && repDoctor != null,
                        "Bác sĩ thay thế phải đang hoạt động và thuộc cùng khoa.");
                    AdminRules.Require(!await ReplacementDoctorHelper.IsDoctorBusyAsync(db, repDoctor!.Id, repDoctor.AccountId, change.Date, change.Shift, ct),
                        $"BS. {repDoctor.FullName} đã có lịch khám hoặc ca trực trong thời gian này.");
                }

                change.ReplacementDoctorId = replacementId;
                decision = await MoveAppointmentsAsync(change, actorId, pendingEmails, ct);
                change.Status = ScheduleExceptionStatus.Approved;
            }
            else
            {
                if (!change.IsIncident)
                    AdminRules.Require(StartOfChange(change) > Now, "Đơn đã quá thời điểm bắt đầu ca, không thể từ chối (phải xử lý quá hạn thành Expired).");
                change.Status = ScheduleExceptionStatus.Rejected;
            }

            change.ApprovedBy = actorId;
            change.ApprovedAt = Now;
            db.AccessLogs.Add(new AccessLog
            {
                AccountId = actorId,
                OccurredAt = Now,
                Action = request.Approve ? "ADMIN_APPROVE_SCHEDULE" : "ADMIN_REJECT_SCHEDULE"
            });

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return decision;
        });

        if (notificationService != null)
        {
            foreach (var (email, subject, body) in pendingEmails)
            {
                await notificationService.SendEmailNotificationAsync(email, subject, body, ct);
            }
        }

        return result;
    }

    private async Task<ScheduleDecisionResult> MoveAppointmentsAsync(
        ScheduleException change,
        int actorId,
        List<(string Email, string Subject, string Body)> pendingEmails,
        CancellationToken ct)
    {
        var day = change.Date.ToDateTime(TimeOnly.MinValue);
        var end = day.AddDays(1);
        var afternoon = day.AddHours(12);
        var from = change.Shift == ExamShift.Afternoon ? afternoon : day;
        var until = change.Shift == ExamShift.Morning ? afternoon : end;

        var slots = await db.AppointmentSlots
            .Where(slot => slot.DoctorId == change.DoctorId && slot.StartTime >= from && slot.StartTime < until)
            .Include(slot => slot.Appointments).ThenInclude(appointment => appointment.Patient)
            .Include(slot => slot.Appointments).ThenInclude(appointment => appointment.BookedByAccount)
            .OrderBy(slot => slot.StartTime).ToListAsync(ct);

        var hasReceivedVisits = await db.Appointments.AnyAsync(appointment =>
            appointment.DoctorId == change.DoctorId
            && ((appointment.StatusId >= 3 && appointment.StatusId <= 6) || appointment.StatusId == (int)AppointmentStatusId.Skipped)
            && ((appointment.Slot != null && appointment.Slot.StartTime >= from && appointment.Slot.StartTime < until)
                || (appointment.Slot == null && appointment.CreatedAt >= from && appointment.CreatedAt < until)), ct);

        AdminRules.Require(!hasReceivedVisits,
            "Ca đã có người khám được tiếp nhận; cần xử lý riêng trước khi điều chỉnh.");

        var moved = 0;
        var rebook = 0;
        var expired = 0;

        var patientIds = slots.SelectMany(s => s.Appointments)
            .Where(a => a.StatusId == (int)AppointmentStatusId.Confirmed)
            .Select(a => a.PatientId).Distinct().ToArray();
        List<AppointmentSlot> candidates = [];
        var occupied = new HashSet<(int PatientId, int SlotId)>();
        var reservations = new Dictionary<int, int>();
        if (patientIds.Length > 0)
        {
            candidates = await db.AppointmentSlots.AsNoTracking()
                .Where(slot => slot.DoctorId != change.DoctorId && slot.Doctor.DepartmentId == change.Doctor.DepartmentId
                    && slot.Doctor.Account.IsActive && slot.StartTime >= from && slot.StartTime < until
                    && slot.StartTime > Now && slot.Status == SlotStatus.Available && slot.BookedCount < slot.Capacity
                    && (!change.ReplacementDoctorId.HasValue || slot.DoctorId == change.ReplacementDoctorId)
                    && !db.ScheduleExceptions.Any(exception => exception.Id != change.Id
                        && exception.DoctorId == slot.DoctorId && exception.Date == change.Date
                        && exception.Status == ScheduleExceptionStatus.Approved
                        && (exception.Shift == null || exception.Shift == (slot.StartTime.Hour < 12 ? ExamShift.Morning : ExamShift.Afternoon)))
                    && (change.ReplacementDoctorId.HasValue
                        || db.DoctorSchedules.Any(schedule => schedule.DoctorId == slot.DoctorId && schedule.RoomId == slot.RoomId
                            && schedule.Status == DoctorScheduleStatus.Approved && schedule.WorkDate == change.Date
                            && schedule.StartTime <= TimeOnly.FromDateTime(slot.StartTime) && schedule.EndTime >= TimeOnly.FromDateTime(slot.EndTime))))
                .ToListAsync(ct);

            var slotIds = candidates.Select(s => s.Id).ToArray();
            var existing = await db.Appointments.AsNoTracking()
                .Where(a => patientIds.Contains(a.PatientId) && a.SlotId.HasValue && slotIds.Contains(a.SlotId.Value)
                    && AppointmentStateMachine.ActiveBookingStatusIds.Contains(a.StatusId))
                .Select(a => new { a.PatientId, SlotId = a.SlotId!.Value })
                .ToListAsync(ct);
            occupied.UnionWith(existing.Select(a => (a.PatientId, a.SlotId)));
        }

        foreach (var source in slots)
        {
            foreach (var appointment in source.Appointments.ToList())
            {
                if (appointment.StatusId == (int)AppointmentStatusId.Pending)
                {
                    ChangeStatus(appointment, AppointmentStatusId.Expired, actorId);
                    appointment.HoldUntil = null;
                    Notify(appointment, "Giữ chỗ đã được giải phóng do bác sĩ thay đổi ca. Vui lòng chọn lịch mới.", pendingEmails);
                    expired++;
                    continue;
                }

                if (appointment.StatusId != (int)AppointmentStatusId.Confirmed)
                {
                    continue;
                }

                var target = SelectTarget(candidates, occupied, appointment.PatientId, source.StartTime, Now);

                if (target == null)
                {
                    appointment.Slot = null;
                    appointment.SlotId = null;
                    appointment.DoctorId = null;
                    appointment.RoomId = null;
                    ChangeStatus(appointment, AppointmentStatusId.RescheduleRequired, actorId);
                    Notify(appointment, "Không còn slot thay thế trong khoa. Vui lòng chọn lịch khám mới.", pendingEmails);
                    rebook++;
                }
                else
                {
                    target.BookedCount++;
                    reservations[target.Id] = reservations.GetValueOrDefault(target.Id) + 1;
                    occupied.Add((appointment.PatientId, target.Id));
                    appointment.SlotId = target.Id;
                    appointment.DoctorId = target.DoctorId;
                    appointment.RoomId = target.RoomId;
                    db.AppointmentStatusHistories.Add(new AppointmentStatusHistory
                    {
                        Appointment = appointment,
                        OldStatusId = 2,
                        NewStatusId = 2,
                        PerformedBy = actorId,
                        ChangedAt = Now
                    });
                    Notify(appointment, $"Lịch khám đã chuyển sang bác sĩ khác trong khoa lúc {target.StartTime:HH:mm dd/MM/yyyy}.", pendingEmails);
                    moved++;
                }
            }

            // Keep referenced slots for historical dates; prevent further bookings into the changed shift.
            source.BookedCount = 0;
            source.Status = SlotStatus.Blocked;
            source.Version++;
        }

        // ReviewAsync owns the serializable transaction and saves all tracked changes before commit.
        if (reservations.Count > 0)
        {
            var ids = reservations.Keys.ToArray();
            var counts = ids.Select(id => reservations[id]).ToArray();
            var reserved = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE appointment_slots AS s
                SET booked_count = s.booked_count + r.qty,
                    version = s.version + r.qty,
                    status = CASE WHEN s.booked_count + r.qty >= s.capacity THEN 'FULL' ELSE 'AVAILABLE' END
                FROM unnest({ids}, {counts}) AS r(id, qty)
                WHERE s.id = r.id AND s.booked_count + r.qty <= s.capacity AND s.status = 'AVAILABLE'
                """, ct);
            AdminRules.Require(reserved == ids.Length, "Slot thay thế vừa hết chỗ. Vui lòng thử lại.");
        }

        return new ScheduleDecisionResult(moved, rebook, expired);
    }

    internal static AppointmentSlot? SelectTarget(IEnumerable<AppointmentSlot> candidates,
        HashSet<(int PatientId, int SlotId)> occupied, int patientId, DateTime sourceTime, DateTime now)
    {
        return candidates.Where(s => s.BookedCount < s.Capacity && s.StartTime > now
                && !occupied.Contains((patientId, s.Id)))
            .OrderBy(s => s.StartTime == sourceTime ? 0 : 1)
            .ThenBy(s => s.BookedCount).ThenBy(s => s.StartTime)
            .FirstOrDefault();
    }

    private void ChangeStatus(Appointment appointment, AppointmentStatusId next, int actorId)
    {
        AdminRules.Require(AppointmentStateMachine.CanTransition((AppointmentStatusId)appointment.StatusId, next),
            "Trạng thái lịch hẹn đã thay đổi.");
        db.AppointmentStatusHistories.Add(new AppointmentStatusHistory
        {
            Appointment = appointment,
            OldStatusId = appointment.StatusId,
            NewStatusId = (int)next,
            PerformedBy = actorId,
            ChangedAt = Now
        });
        appointment.StatusId = (int)next;
    }

    private void Notify(Appointment appointment, string content, List<(string Email, string Subject, string Body)> pendingEmails)
    {
        if (appointment.BookedBy.HasValue)
        {
            db.Notifications.Add(new Notification
            {
                AccountId = appointment.BookedBy.Value,
                Appointment = appointment,
                Title = "Điều chỉnh lịch khám",
                Content = appointment.Patient.FullName + ": " + content,
                CreatedAt = Now
            });
        }

        var email = !string.IsNullOrWhiteSpace(appointment.ContactEmail)
            ? appointment.ContactEmail
            : appointment.BookedByAccount?.Email;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var body = $"<p>Xin chào,</p><p>Lịch hẹn <strong>{System.Net.WebUtility.HtmlEncode(appointment.AppointmentCode)}</strong> của người khám <strong>{System.Net.WebUtility.HtmlEncode(appointment.Patient.FullName)}</strong> vừa có cập nhật từ Bệnh viện MediCare:</p><p>{System.Net.WebUtility.HtmlEncode(content)}</p>";
            pendingEmails.Add((email, $"[MediCare] Thông báo điều chỉnh lịch khám {appointment.AppointmentCode}", body));
        }
    }

    private static DateTime StartOfChange(ScheduleException change) =>
        change.Date.ToDateTime(change.Shift == ExamShift.Afternoon ? new TimeOnly(13, 0) : new TimeOnly(7, 30));

    private static string ShiftName(ExamShift? shift) => shift == null ? "Cả ngày"
        : shift == ExamShift.Morning ? "Sáng" : "Chiều";

    private static string TypeName(ScheduleExceptionType type) => type switch
    {
        ScheduleExceptionType.Leave => "Nghỉ phép",
        ScheduleExceptionType.Training => "Đào tạo",
        ScheduleExceptionType.Surgery => "Phẫu thuật",
        _ => "Đổi ca"
    };
}
