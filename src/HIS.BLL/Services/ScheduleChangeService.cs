using System.Data;
using HIS.BLL.Common;
using HIS.BLL.Interfaces;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Services;

public partial class ScheduleChangeService(
    HIS.DAL.AppDbContext db,
    TimeProvider clock,
    INotificationService? notificationService = null,
    ISystemConfigurationService? configService = null) : IScheduleChangeService
{
    public async Task<Result<int>> CreateExceptionAsync(
        int doctorAccountId,
        DateOnly date,
        ExamShift? shift,
        ScheduleExceptionType type,
        string reason,
        int? replacementDoctorId = null,
        CancellationToken ct = default,
        bool isIncident = false)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Failure<int>("VALIDATION", "Vui lòng nhập lý do xin nghỉ / đổi ca.");

        var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == doctorAccountId, ct);
        if (doctor == null)
            return Result.Failure<int>("NOT_FOUND", "Không tìm thấy hồ sơ bác sĩ của tài khoản.");

        if (replacementDoctorId.HasValue)
        {
            if (replacementDoctorId.Value == doctor.Id)
                return Result.Failure<int>("VALIDATION", "Bác sĩ thay thế không được trùng với bác sĩ xin nghỉ.");

            var repExists = await db.Doctors.AsNoTracking()
                .AnyAsync(d => d.Id == replacementDoctorId.Value && d.DepartmentId == doctor.DepartmentId, ct);
            if (!repExists)
                return Result.Failure<int>("VALIDATION", "Bác sĩ thay thế phải thuộc cùng chuyên khoa.");
        }

        var nowLocal = DateTime.SpecifyKind(clock.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        var matchedSchedule = await db.DoctorSchedules
            .AsNoTracking()
            .Where(s => s.DoctorId == doctor.Id
                     && s.WorkDate == date
                     && (!shift.HasValue || s.Shift == shift.Value)
                     && s.Status != DoctorScheduleStatus.Cancelled
                     && s.Status != DoctorScheduleStatus.Rejected)
            .OrderBy(s => s.StartTime)
            .FirstOrDefaultAsync(ct);

        bool isUrgent = false;
        if (matchedSchedule != null)
        {
            var shiftStartLocal = date.ToDateTime(matchedSchedule.StartTime);
            if (shiftStartLocal <= nowLocal)
            {
                if (!isIncident)
                    return Result.Failure<int>("PAST_SHIFT", "Ca trực đã bắt đầu hoặc đã qua giờ trực, không thể gửi đơn đổi ca thông thường. Vui lòng ghi nhận theo quy trình sự cố.");
            }
            else if (isIncident)
            {
                return Result.Failure<int>("VALIDATION", "Sự cố quá giờ trực chỉ áp dụng cho ca trực đã bắt đầu hoặc đã qua.");
            }
            else
            {
                int minHours = configService != null
                    ? await configService.GetIntAsync("SHIFT_CHANGE_MIN_HOURS", 48, ct)
                    : 48;
                bool urgentAllowed = configService == null ||
                    await configService.GetBoolAsync("SHIFT_CHANGE_URGENT_ALLOWED", true, ct);

                double hoursAhead = (shiftStartLocal - nowLocal).TotalHours;
                if (hoursAhead < minHours)
                {
                    if (!urgentAllowed)
                        return Result.Failure<int>("TOO_LATE", $"Phải gửi đơn xin nghỉ / đổi ca trước giờ bắt đầu ca tối thiểu {minHours} giờ.");
                    isUrgent = true;
                }
            }
        }
        else
        {
            if (isIncident)
                return Result.Failure<int>("NOT_FOUND", "Không tìm thấy ca trực của bác sĩ vào ngày/ca đã chọn để báo cáo sự cố quá giờ.");
            if (date < DateOnly.FromDateTime(nowLocal))
                return Result.Failure<int>("PAST_SHIFT", "Ngày trực đã qua, không thể gửi đơn đổi ca thông thường.");
        }

        var entity = new ScheduleException
        {
            ScheduleId = matchedSchedule?.Id,
            DoctorId = doctor.Id,
            Date = date,
            Shift = shift,
            Type = type,
            IsUrgent = !isIncident && isUrgent,
            IsIncident = isIncident,
            ReplacementDoctorId = replacementDoctorId,
            Reason = reason.Trim(),
            Status = ScheduleExceptionStatus.Pending,
            CreatedAt = nowLocal
        };

        db.ScheduleExceptions.Add(entity);
        await db.SaveChangesAsync(ct);
        return Result.Success(entity.Id);
    }

    public async Task<Result> ProcessDoctorLeaveAsync(int doctorId, DateOnly date, string? shift, int? replacementDoctorId, CancellationToken ct = default)
    {
        if (doctorId <= 0)
        {
            return Result.Failure("INVALID_DOCTOR", "Bác sĩ không hợp lệ.");
        }

        ExamShift? parsedShift = null;
        if (!string.IsNullOrWhiteSpace(shift))
        {
            var normalized = shift.Trim().ToUpperInvariant();
            parsedShift = normalized switch
            {
                "MORNING" or "SÁNG" => ExamShift.Morning,
                "AFTERNOON" or "CHIỀU" => ExamShift.Afternoon,
                _ => null
            };
        }

        var pendingEmails = new List<(string Email, string Subject, string Body)>();

        try
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                pendingEmails.Clear();
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(11028, 1)", ct);

                var doctor = await db.Doctors
                    .Include(d => d.Account)
                    .FirstOrDefaultAsync(d => d.Id == doctorId, ct);
                if (doctor == null)
                {
                    throw new InvalidOperationException("Không tìm thấy bác sĩ.");
                }

                if (replacementDoctorId.HasValue)
                {
                    var repValid = await db.Doctors.AnyAsync(d => d.Id == replacementDoctorId.Value
                        && d.DepartmentId == doctor.DepartmentId
                        && d.Account.IsActive
                        && d.Id != doctorId, ct);
                    if (!repValid)
                    {
                        throw new InvalidOperationException("Bác sĩ thay thế phải đang hoạt động và thuộc cùng khoa.");
                    }
                }

                var change = new ScheduleException
                {
                    DoctorId = doctorId,
                    Doctor = doctor,
                    Date = date,
                    Shift = parsedShift,
                    Type = ScheduleExceptionType.Leave,
                    Reason = "Điều phối nghỉ đột xuất",
                    Status = ScheduleExceptionStatus.Approved,
                    ReplacementDoctorId = replacementDoctorId,
                    CreatedAt = Now,
                    ApprovedAt = Now
                };

                db.ScheduleExceptions.Add(change);
                await MoveAppointmentsAsync(change, doctor.AccountId, pendingEmails, ct);

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            });

            if (notificationService != null)
            {
                foreach (var (email, subject, body) in pendingEmails)
                {
                    await notificationService.SendEmailNotificationAsync(email, subject, body, ct);
                }
            }

            return Result.Success();
        }
        catch (InvalidOperationException ex)
        {
            return Result.Failure("SCHEDULE_LEAVE_FAILED", ex.Message);
        }
    }
}
