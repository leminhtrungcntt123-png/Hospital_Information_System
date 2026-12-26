using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Cryptography;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace HIS.BLL.Services;

public sealed class GuestBookingService(
    AppDbContext db,
    TimeProvider clock,
    IOptions<BookingOptions> options,
    ISystemConfigurationService? configService = null) : IGuestBookingService
{
    private DateTime Now => DateTime.SpecifyKind(clock.GetLocalNow().DateTime, DateTimeKind.Unspecified);
    private DateOnly Today => DateOnly.FromDateTime(Now);

    public async Task<Result<IReadOnlyList<DateOnly>>> GetAvailableDatesAsync(
        int doctorId,
        int days = 7,
        CancellationToken ct = default)
    {
        if (doctorId <= 0)
        {
            return Result.Failure<IReadOnlyList<DateOnly>>("InvalidDoctor", "Vui lòng chọn bác sĩ hợp lệ.");
        }

        var daysAhead = configService != null
            ? await configService.GetIntAsync("BOOKING_SLOT_GENERATION_DAYS_AHEAD", options.Value.SlotGenerationDaysAhead, ct)
            : options.Value.SlotGenerationDaysAhead;
        var maxDaysAhead = Math.Max(1, daysAhead);
        var windowDays = Math.Clamp(days, 1, maxDaysAhead + 1);
        var startDate = Today;
        var endDate = Today.AddDays(Math.Min(windowDays - 1, maxDaysAhead));

        var schedules = await db.DoctorSchedules
            .AsNoTracking()
            .Include(s => s.Room)
            .Include(s => s.Doctor)
            .Where(s => s.DoctorId == doctorId
                && s.Doctor.Account.IsActive
                && s.Doctor.Account.Role.Code == "DOCTOR"
                && s.RoomId.HasValue
                && s.Room != null
                && s.Room.DepartmentId == s.Doctor.DepartmentId
                && s.Status == DoctorScheduleStatus.Approved
                && s.WorkDate >= startDate
                && s.WorkDate <= endDate
                && !db.ScheduleExceptions.Any(e => e.DoctorId == doctorId
                    && e.Date == s.WorkDate
                    && e.Status == ScheduleExceptionStatus.Approved
                    && (e.Shift == null || e.Shift == s.Shift)))
            .OrderBy(s => s.WorkDate)
            .ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        if (schedules.Count == 0)
        {
            return Result.Success<IReadOnlyList<DateOnly>>(Array.Empty<DateOnly>());
        }

        var rangeStart = startDate.ToDateTime(TimeOnly.MinValue);
        var rangeEnd = endDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var slots = await db.AppointmentSlots
            .AsNoTracking()
            .Where(s => s.DoctorId == doctorId && s.StartTime >= rangeStart && s.StartTime < rangeEnd)
            .ToListAsync(ct);

        var slotsByDate = slots
            .GroupBy(s => DateOnly.FromDateTime(s.StartTime))
            .ToDictionary(g => g.Key, g => g.ToList());

        var availableDates = new List<DateOnly>();
        foreach (var group in schedules.GroupBy(s => s.WorkDate).OrderBy(g => g.Key))
        {
            var date = group.Key;
            slotsByDate.TryGetValue(date, out var daySlots);
            daySlots ??= [];

            var hasAvailableSlot = false;
            foreach (var schedule in group)
            {
                var start = date.ToDateTime(schedule.StartTime);
                var end = date.ToDateTime(schedule.EndTime);
                if (schedule.SlotDurationMinutes <= 0 || end <= start)
                {
                    continue;
                }

                var count = (int)((end - start).TotalMinutes / schedule.SlotDurationMinutes);
                if (count <= 0)
                {
                    continue;
                }

                for (var index = 0; index < count; index++)
                {
                    var time = start.AddMinutes(index * schedule.SlotDurationMinutes);
                    if (time <= Now)
                    {
                        continue;
                    }

                    var existing = daySlots.SingleOrDefault(s => s.StartTime == time);
                    if (existing != null && (existing.Status != SlotStatus.Available || existing.RoomId != schedule.RoomId
                        || existing.EndTime != time.AddMinutes(schedule.SlotDurationMinutes)))
                    {
                        continue;
                    }

                    var available = (existing?.Capacity ?? 1) - (existing?.BookedCount ?? 0);
                    if (available > 0)
                    {
                        hasAvailableSlot = true;
                        break;
                    }
                }

                if (hasAvailableSlot)
                {
                    break;
                }
            }

            if (hasAvailableSlot)
            {
                availableDates.Add(date);
            }
        }

        return Result.Success<IReadOnlyList<DateOnly>>(availableDates);
    }

    public async Task<Result<IReadOnlyList<GuestBookingSlot>>> GetSlotsAsync(
        int doctorId,
        DateOnly date,
        CancellationToken ct = default)
    {
        var daysAhead = configService != null
            ? await configService.GetIntAsync("BOOKING_SLOT_GENERATION_DAYS_AHEAD", options.Value.SlotGenerationDaysAhead, ct)
            : options.Value.SlotGenerationDaysAhead;
        if (doctorId <= 0 || date < Today || date > Today.AddDays(daysAhead))
        {
            return Result.Failure<IReadOnlyList<GuestBookingSlot>>("InvalidDate", "Chọn bác sĩ và ngày khám trong thời gian bệnh viện đang nhận lịch.");
        }

        var schedules = await db.DoctorSchedules
            .AsNoTracking()
            .Include(s => s.Room)
            .Include(s => s.Doctor)
            .Where(s => s.DoctorId == doctorId
                && s.Doctor.Account.IsActive
                && s.Doctor.Account.Role.Code == "DOCTOR"
                && s.RoomId.HasValue
                && s.Room != null
                && s.Room.DepartmentId == s.Doctor.DepartmentId
                && s.Status == DoctorScheduleStatus.Approved
                && s.WorkDate == date
                && !db.ScheduleExceptions.Any(e => e.DoctorId == doctorId
                    && e.Date == date
                    && e.Status == ScheduleExceptionStatus.Approved
                    && (e.Shift == null || e.Shift == s.Shift)))
            .OrderBy(s => s.StartTime)
            .ToListAsync(ct);
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var slots = await db.AppointmentSlots
            .AsNoTracking()
            .Where(s => s.DoctorId == doctorId && s.StartTime >= dayStart && s.StartTime < dayStart.AddDays(1))
            .ToListAsync(ct);
        var result = new List<GuestBookingSlot>();
        foreach (var schedule in schedules)
        {
            var start = date.ToDateTime(schedule.StartTime);
            var end = date.ToDateTime(schedule.EndTime);
            if (schedule.SlotDurationMinutes <= 0 || end <= start)
            {
                continue;
            }
            var count = (int)((end - start).TotalMinutes / schedule.SlotDurationMinutes);
            if (count <= 0)
            {
                continue;
            }
            for (var index = 0; index < count; index++)
            {
                var time = start.AddMinutes(index * schedule.SlotDurationMinutes);
                if (time <= Now)
                {
                    continue;
                }
                var existing = slots.SingleOrDefault(s => s.StartTime == time);
                if (existing != null && (existing.Status != SlotStatus.Available || existing.RoomId != schedule.RoomId
                    || existing.EndTime != time.AddMinutes(schedule.SlotDurationMinutes)))
                {
                    continue;
                }
                var available = (existing?.Capacity ?? 1) - (existing?.BookedCount ?? 0);
                if (available > 0 && result.All(s => s.StartTime != time))
                {
                    result.Add(new(schedule.Id, time, time.AddMinutes(schedule.SlotDurationMinutes), schedule.Room?.RoomNumber ?? string.Empty, available));
                }
            }
        }
        return Result.Success<IReadOnlyList<GuestBookingSlot>>(result);
    }

    public async Task<Result<int>> GetSlotRemainingAsync(
        int scheduleId,
        DateTime startTime,
        CancellationToken ct = default)
    {
        if (scheduleId <= 0 || startTime == default)
        {
            return Result.Failure<int>("SlotUnavailable", "Lịch khám không còn khả dụng. Hãy chọn lại.");
        }

        var normalizedStart = DateTime.SpecifyKind(startTime, DateTimeKind.Unspecified);
        var schedule = await db.DoctorSchedules
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == scheduleId, ct);
        if (schedule == null)
        {
            return Result.Failure<int>("SlotUnavailable", "Lịch khám không còn khả dụng. Hãy chọn lại.");
        }

        var available = await GetSlotsAsync(schedule.DoctorId, DateOnly.FromDateTime(normalizedStart), ct);
        var choice = available.Value?.SingleOrDefault(s => s.ScheduleId == scheduleId && s.StartTime == normalizedStart);
        if (!available.IsSuccess || choice == null || choice.Remaining <= 0)
        {
            return Result.Failure<int>("SlotUnavailable", "Khung giờ khám đã trôi qua hoặc vừa hết chỗ. Hãy chọn lại khung giờ khác.");
        }

        return Result.Success(choice.Remaining);
    }

    public async Task<Result<GuestBookingReceipt>> ConfirmAsync(
        GuestBookingRequest request,
        CancellationToken ct = default)
    {
        var validation = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), validation, true)
            || string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length < 2
            || request.DateOfBirth > Today || request.DateOfBirth < Today.AddYears(-130)
            || request.StartTime.Kind != DateTimeKind.Unspecified)
        {
            return Result.Failure<GuestBookingReceipt>("InvalidInput", "Kiểm tra họ tên, ngày sinh, số điện thoại và giờ khám.");
        }

        var phone = request.PhoneNumber.StartsWith("+84", StringComparison.Ordinal) ? "0" + request.PhoneNumber[3..] : request.PhoneNumber;
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // Serialize guest requests for one contact before checking duplicate/active bookings.
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({phone}))", ct);
                if (request.PatientId.HasValue && request.PatientId.Value > 0)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(77021, {request.PatientId.Value})", ct);
                }
                var schedule = await db.DoctorSchedules
                    .FromSqlInterpolated($"SELECT * FROM doctor_schedules WHERE id = {request.ScheduleId} FOR UPDATE")
                    .AsNoTracking()
                    .SingleOrDefaultAsync(ct);
                if (schedule == null)
                {
                    return Result.Failure<GuestBookingReceipt>("SlotUnavailable", "Lịch khám không còn khả dụng. Hãy chọn lại.");
                }
                var date = DateOnly.FromDateTime(request.StartTime);
                var available = await GetSlotsAsync(schedule.DoctorId, date, ct);
                var choice = available.Value?.SingleOrDefault(s => s.ScheduleId == request.ScheduleId && s.StartTime == request.StartTime);
                if (!available.IsSuccess || choice == null)
                {
                    return Result.Failure<GuestBookingReceipt>("SlotUnavailable", "Khung giờ khám đã trôi qua hoặc vừa hết chỗ. Hãy chọn lại khung giờ khác.");
                }

                var fullName = request.FullName.Trim();
                var dayStart = date.ToDateTime(TimeOnly.MinValue);
                var dayEnd = date.AddDays(1).ToDateTime(TimeOnly.MinValue);

                var activeByPhone = db.Appointments.Where(a => a.Patient.PhoneNumber == phone
                    && a.StatusId >= 1 && a.StatusId <= 5
                    && a.Slot != null && a.Slot.StartTime > Now);

                var maxActive = configService != null
                    ? await configService.GetIntAsync("BOOKING_MAX_ACTIVE_APPOINTMENTS", options.Value.MaxActiveAppointmentsPerAccount, ct)
                    : options.Value.MaxActiveAppointmentsPerAccount;
                if (await activeByPhone.CountAsync(ct) >= maxActive)
                {
                    return Result.Failure<GuestBookingReceipt>("DuplicateBooking", "Số điện thoại này đã đạt giới hạn lịch khám đang hiệu lực. Vui lòng kiểm tra mã lịch đã lưu hoặc liên hệ quầy tiếp nhận.");
                }

                var requestedPatientId = request.PatientId.HasValue && request.PatientId.Value > 0
                    ? request.PatientId.Value
                    : (int?)null;

                var samePatientActive = db.Appointments.Where(a =>
                    a.StatusId >= 1 && a.StatusId <= 5
                    && a.Slot != null && a.Slot.StartTime > Now
                    && ((requestedPatientId.HasValue && a.PatientId == requestedPatientId.Value)
                        || (a.Patient.PhoneNumber == phone
                            && a.Patient.FullName == fullName
                            && a.Patient.DateOfBirth == request.DateOfBirth)));

                if (await samePatientActive.AnyAsync(a =>
                        a.Slot!.StartTime < choice.EndTime && a.Slot.EndTime > choice.StartTime, ct))
                {
                    return Result.Failure<GuestBookingReceipt>("DuplicateBooking",
                        "Người khám này đã có lịch hẹn trùng khung giờ này (kể cả với bác sĩ khác). Mỗi người chỉ được đặt 1 lịch trong cùng khung giờ, vui lòng chọn khung giờ khác.");
                }

                if (await samePatientActive.AnyAsync(a =>
                        a.DoctorId == schedule.DoctorId
                        && a.Slot!.StartTime >= dayStart
                        && a.Slot.StartTime < dayEnd, ct))
                {
                    return Result.Failure<GuestBookingReceipt>("DuplicateBooking",
                        "Người khám này đã có lịch khám với bác sĩ này trong ngày đã chọn. Vui lòng kiểm tra mã lịch đã lưu hoặc chọn ngày khác.");
                }

                var slot = await db.AppointmentSlots.AsNoTracking().SingleOrDefaultAsync(s => s.DoctorId == schedule.DoctorId && s.StartTime == request.StartTime, ct);
                if (slot == null)
                {
                    slot = new AppointmentSlot
                    {
                        ScheduleId = schedule.Id,
                        DoctorId = schedule.DoctorId,
                        RoomId = schedule.RoomId ?? 0,
                        StartTime = choice.StartTime,
                        EndTime = choice.EndTime,
                        Capacity = choice.Remaining
                    };
                    db.AppointmentSlots.Add(slot);
                    await db.SaveChangesAsync(ct);
                    db.Entry(slot).State = EntityState.Detached;
                }
                var updated = await db.AppointmentSlots.Where(s => s.Id == slot.Id && s.Status == SlotStatus.Available && s.BookedCount < s.Capacity)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.BookedCount, s => s.BookedCount + 1)
                        .SetProperty(s => s.Status, s => s.BookedCount + 1 >= s.Capacity ? SlotStatus.Full : SlotStatus.Available)
                        .SetProperty(s => s.Version, s => s.Version + 1), ct);
                if (updated != 1)
                {
                    return Result.Failure<GuestBookingReceipt>("SlotUnavailable", "Khung giờ vừa hết chỗ. Hãy chọn lại.");
                }

                // Matching submitted identity never grants a guest access to the existing medical record.
                Patient? patient = null;
                if (request.PatientId.HasValue && request.PatientId.Value > 0 && request.BookedByAccountId.HasValue)
                {
                    var isAuthorized = await db.AccountPatientProfiles.AnyAsync(
                        link => link.AccountId == request.BookedByAccountId.Value
                             && link.PatientId == request.PatientId.Value
                             && link.Status == LinkStatus.Active, ct);

                    if (isAuthorized)
                    {
                        patient = await db.Patients.FirstOrDefaultAsync(p => p.Id == request.PatientId.Value, ct);
                    }
                }
                if (patient == null)
                {
                    patient = await db.Patients.FirstOrDefaultAsync(p => p.FullName == fullName
                        && p.DateOfBirth == request.DateOfBirth && p.PhoneNumber == phone, ct);
                }
                if (patient == null)
                {
                    patient = new Patient
                    {
                        FullName = fullName,
                        DateOfBirth = request.DateOfBirth,
                        PhoneNumber = phone,
                        Gender = request.Gender,
                        NationalId = string.IsNullOrWhiteSpace(request.MedicalCode) ? null : request.MedicalCode.Trim(),
                        Address = request.Address?.Trim(),
                        CreatedAt = Now
                    };
                }
                var contactEmail = string.IsNullOrWhiteSpace(request.Email)
                    ? null
                    : request.Email.Trim().ToLowerInvariant();
                if (contactEmail == null && request.BookedByAccountId.HasValue)
                {
                    contactEmail = await db.Accounts
                        .AsNoTracking()
                        .Where(a => a.Id == request.BookedByAccountId.Value)
                        .Select(a => a.Email)
                        .FirstOrDefaultAsync(ct);
                }

                var appointment = new Appointment
                {
                    AppointmentCode = "HIS-" + choice.StartTime.ToString("yyyyMMdd") + "-" + RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 6),
                    Patient = patient,
                    SlotId = slot.Id,
                    DoctorId = schedule.DoctorId,
                    RoomId = schedule.RoomId,
                    DepartmentId = (await db.Doctors.AsNoTracking().SingleAsync(d => d.Id == schedule.DoctorId, ct)).DepartmentId,
                    StatusId = (int)AppointmentStatusId.Confirmed,
                    BookingChannel = BookingChannel.Web,
                    VisitType = VisitType.Scheduled,
                    BookedBy = request.BookedByAccountId,
                    ContactEmail = contactEmail,
                    Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
                    CreatedAt = Now,
                    UpdatedAt = Now
                };
                appointment.StatusHistory.Add(new AppointmentStatusHistory { NewStatusId = (int)AppointmentStatusId.Confirmed, ChangedAt = Now });
                db.Appointments.Add(appointment);
                await db.SaveChangesAsync(ct);
                var receipt = await db.Appointments.AsNoTracking().Where(a => a.Id == appointment.Id)
                    .Select(a => new GuestBookingReceipt(a.AppointmentCode, fullName, a.Doctor!.FullName, a.Department!.Name, a.Room!.RoomNumber, choice.StartTime, choice.EndTime))
                    .SingleAsync(ct);
                await transaction.CommitAsync(ct);
                return Result.Success(receipt);
            }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await transaction.RollbackAsync(ct);
                return Result.Failure<GuestBookingReceipt>("BookingConflict", "Lịch khám vừa thay đổi. Vui lòng tải lại khung giờ và thử lại.");
            }
        });
    }
}
