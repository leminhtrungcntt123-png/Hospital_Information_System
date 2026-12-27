using System.Globalization;
using System.Security.Claims;
using HIS.BLL.Common;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using HIS.Web.Common;
using HIS.Web.Models.Chat;
using HIS.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HIS.Web.Controllers;

[ApiController]
[Authorize(Policy = HospitalChatBearerDefaults.ReadPolicyName)]
public sealed class ChatDataController(
    AppDbContext db,
    IDepartmentService departmentService,
    ITriageRuleProvider triageRuleProvider,
    TimeProvider clock,
    IOptions<BookingOptions> bookingOptions,
    ILogger<ChatDataController> logger,
    ISystemConfigurationService? configService = null) : ControllerBase
{
    private static readonly int[] ActiveBookingStatusIds =
    [
        (int)AppointmentStatusId.Pending, (int)AppointmentStatusId.Confirmed,
        (int)AppointmentStatusId.CheckedIn, (int)AppointmentStatusId.ReadyForDoctor,
        (int)AppointmentStatusId.InProgress, (int)AppointmentStatusId.Skipped
    ];
    [AllowAnonymous]
    [HttpGet("/api/departments")]
    public async Task<IActionResult> GetDepartments(CancellationToken ct)
    {
        try
        {
            var departments = await departmentService.GetBookableClinicalDepartmentsAsync(ct);
            var payload = departments
                .Select(d => new DepartmentPublicChatDto(d.Id, d.Name))
                .ToList();
            return Ok(payload);
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Failed to load public departments: {ErrorType}", ex.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Chưa tải được danh mục chuyên khoa. Vui lòng thử lại sau." });
        }
    }

    [HttpGet("/api/triage-rules")]
    public async Task<IActionResult> GetTriageRules(CancellationToken ct)
    {
        var rules = await triageRuleProvider.GetActiveRulesAsync(ct);
        return Ok(rules);
    }

    [HttpGet("/api/doctors/available")]
    public async Task<IActionResult> GetAvailableDoctors(
        [FromQuery] int? departmentId,
        [FromQuery] string? date,
        CancellationToken ct)
    {
        if (!departmentId.HasValue || departmentId.Value <= 0)
        {
            return BadRequest(new { message = "departmentId must be a positive integer." });
        }

        if (string.IsNullOrWhiteSpace(date)
            || !DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
        {
            return BadRequest(new { message = "date must use YYYY-MM-DD format." });
        }

        var now = DateTime.SpecifyKind(clock.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        var today = DateOnly.FromDateTime(now);
        var booking = configService != null
            ? await configService.GetBookingOptionsAsync(ct)
            : bookingOptions.Value;
        var daysAhead = booking.SlotGenerationDaysAhead;
        if (parsedDate < today || parsedDate > today.AddDays(daysAhead))
        {
            return Ok(Array.Empty<AvailableDoctorDto>());
        }

        var doctors = await db.Doctors
            .AsNoTracking()
            .Where(d => d.DepartmentId == departmentId.Value
                && d.Account.IsActive
                && d.Account.Role.Code == "DOCTOR")
            .OrderBy(d => d.FullName)
            .Select(d => new
            {
                d.Id,
                d.FullName,
                DepartmentName = d.Department.Name
            })
            .ToListAsync(ct);

        if (doctors.Count == 0)
        {
            return Ok(Array.Empty<AvailableDoctorDto>());
        }

        var doctorIds = doctors.Select(d => d.Id).ToList();
        var schedules = await db.DoctorSchedules
            .AsNoTracking()
            .Where(s => doctorIds.Contains(s.DoctorId)
                && s.RoomId.HasValue
                && s.Room != null
                && s.Room.IsActive
                && s.Room.DepartmentId == departmentId.Value
                && s.Status == DoctorScheduleStatus.Approved
                && s.WorkDate == parsedDate
                && !db.ScheduleExceptions.Any(e => e.DoctorId == s.DoctorId
                    && e.Date == parsedDate
                    && e.Status == ScheduleExceptionStatus.Approved
                    && (e.Shift == null || e.Shift == s.Shift)))
            .OrderBy(s => s.StartTime)
            .Select(s => new
            {
                s.Id,
                s.DoctorId,
                s.RoomId,
                s.StartTime,
                s.EndTime,
                s.SlotDurationMinutes
            })
            .ToListAsync(ct);

        if (schedules.Count == 0)
        {
            return Ok(Array.Empty<AvailableDoctorDto>());
        }

        var dayStart = parsedDate.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        var existingSlots = await db.AppointmentSlots
            .AsNoTracking()
            .Where(s => doctorIds.Contains(s.DoctorId) && s.StartTime >= dayStart && s.StartTime < dayEnd)
            .Select(s => new
            {
                s.ScheduleId,
                s.DoctorId,
                s.RoomId,
                s.StartTime,
                s.EndTime,
                s.Status,
                s.Capacity,
                s.BookedCount
            })
            .ToListAsync(ct);

        var scheduleIds = schedules.Select(s => s.Id).ToList();
        var activeWebCounts = await db.Appointments
            .AsNoTracking()
            .Where(a => a.BookingChannel == BookingChannel.Web
                && ActiveBookingStatusIds.Contains(a.StatusId)
                && a.Slot != null
                && a.Slot.ScheduleId.HasValue
                && scheduleIds.Contains(a.Slot.ScheduleId.Value))
            .GroupBy(a => a.Slot!.ScheduleId!.Value)
            .Select(g => new { ScheduleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ScheduleId, x => x.Count, ct);

        int defaultCap = Math.Max(1, booking.DefaultSlotCapacity);
        var schedulesByDoctor = schedules.GroupBy(s => s.DoctorId).ToDictionary(g => g.Key, g => g.ToList());
        var slotsByDoctorAndTime = existingSlots
            .GroupBy(s => (s.DoctorId, s.StartTime))
            .ToDictionary(g => g.Key, g => g.ToList());

        var availableDoctors = new List<AvailableDoctorDto>();
        foreach (var doctor in doctors)
        {
            if (!schedulesByDoctor.TryGetValue(doctor.Id, out var docSchedules))
            {
                continue;
            }

            var mappedSlots = new List<AvailableSlotDto>();
            var seenTimes = new HashSet<DateTime>();
            foreach (var schedule in docSchedules)
            {
                var start = parsedDate.ToDateTime(schedule.StartTime);
                var end = parsedDate.ToDateTime(schedule.EndTime);
                if (schedule.SlotDurationMinutes <= 0 || end <= start)
                {
                    continue;
                }

                var count = (int)((end - start).TotalMinutes / schedule.SlotDurationMinutes);
                if (count <= 0)
                {
                    continue;
                }

                int shiftCapacity = 0;
                for (var index = 0; index < count; index++)
                {
                    var quotaTime = start.AddMinutes(index * schedule.SlotDurationMinutes);
                    slotsByDoctorAndTime.TryGetValue((doctor.Id, quotaTime), out var quotaMatches);
                    var existingForQuota = quotaMatches?.FirstOrDefault(s => s.ScheduleId == schedule.Id)
                        ?? quotaMatches?.FirstOrDefault();
                    if (existingForQuota != null && existingForQuota.Status == SlotStatus.Blocked)
                    {
                        continue;
                    }
                    shiftCapacity += existingForQuota?.Capacity ?? defaultCap;
                }

                var onlineQuota = QueuePriorityRules.CalculateOnlineShiftQuota(shiftCapacity, booking.OnlineQuotaPercent);
                var shiftOnlineRemaining = Math.Max(0, onlineQuota - activeWebCounts.GetValueOrDefault(schedule.Id));
                if (shiftOnlineRemaining <= 0)
                {
                    continue;
                }

                for (var index = 0; index < count; index++)
                {
                    var time = start.AddMinutes(index * schedule.SlotDurationMinutes);
                    var slotEnd = time.AddMinutes(schedule.SlotDurationMinutes);
                    if (time <= now || !seenTimes.Add(time))
                    {
                        continue;
                    }

                    slotsByDoctorAndTime.TryGetValue((doctor.Id, time), out var matches);
                    var existing = matches is { Count: 1 } ? matches[0] : null;
                    if (existing != null && (existing.Status != SlotStatus.Available
                        || existing.RoomId != schedule.RoomId
                        || existing.EndTime != slotEnd))
                    {
                        continue;
                    }

                    var slotRemaining = (existing?.Capacity ?? defaultCap) - (existing?.BookedCount ?? 0);
                    var remaining = Math.Min(slotRemaining, shiftOnlineRemaining);
                    if (remaining > 0)
                    {
                        mappedSlots.Add(new AvailableSlotDto(
                            schedule.Id,
                            time.ToString("HH:mm", CultureInfo.InvariantCulture),
                            slotEnd.ToString("HH:mm", CultureInfo.InvariantCulture)));
                    }
                }
            }

            if (mappedSlots.Count > 0)
            {
                availableDoctors.Add(new AvailableDoctorDto(
                    doctor.Id,
                    doctor.FullName,
                    doctor.DepartmentName,
                    mappedSlots));
            }
        }

        return Ok(availableDoctors);
    }

    [HttpGet("/api/me/profile")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetMyProfile(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!TryGetAccountId(out var accountId))
        {
            return Unauthorized();
        }

        var profile = await db.AccountPatientProfiles
            .AsNoTracking()
            .Where(l => l.AccountId == accountId
                && l.Status == LinkStatus.Active
                && l.Relationship == PatientRelationship.Self)
            .Select(l => new
            {
                l.AccountId,
                l.Patient.FullName,
                l.Patient.DateOfBirth,
                l.Patient.Gender
            })
            .FirstOrDefaultAsync(ct);

        if (profile == null)
        {
            return NotFound(new { message = "Patient profile not found." });
        }

        return Ok(new PatientChatProfileDto(
            profile.AccountId,
            profile.FullName,
            profile.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            profile.Gender?.ToString() ?? string.Empty));
    }

    [HttpGet("/api/me/appointments")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetMyAppointments([FromQuery] string? date, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!TryGetAccountId(out var accountId))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(date)
            || !DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
        {
            return BadRequest(new { message = "date must use YYYY-MM-DD format." });
        }

        var dayStart = parsedDate.ToDateTime(TimeOnly.MinValue);
        var dayEnd = parsedDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var items = await db.Appointments
            .AsNoTracking()
            .Where(a => (a.BookedBy == accountId
                    || db.AccountPatientProfiles.Any(l =>
                        l.AccountId == accountId
                        && l.Status == LinkStatus.Active
                        && l.PatientId == a.PatientId))
                && ((a.Slot != null && a.Slot.StartTime >= dayStart && a.Slot.StartTime < dayEnd)
                    || (a.Slot == null && a.CreatedAt >= dayStart && a.CreatedAt < dayEnd)))
            .OrderBy(a => a.Slot != null ? a.Slot.StartTime : a.CreatedAt)
            .Select(a => new
            {
                StartTime = a.Slot != null ? a.Slot.StartTime : a.CreatedAt,
                DepartmentName = a.Department != null ? a.Department.Name : "—",
                DoctorName = a.Doctor != null ? a.Doctor.FullName : "Chưa phân công",
                RoomName = a.Room != null
                    ? (!string.IsNullOrWhiteSpace(a.Room.RoomName) ? a.Room.RoomName : a.Room.RoomNumber)
                    : "—",
                StatusName = a.Status.Name
            })
            .ToListAsync(ct);

        var response = items.Select(a => new PatientChatAppointmentDto(
            accountId,
            DateOnly.FromDateTime(a.StartTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            a.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            a.DepartmentName,
            a.DoctorName,
            a.RoomName,
            a.StatusName)).ToList();

        return Ok(response);
    }

    private bool TryGetAccountId(out int accountId) =>
        int.TryParse(User.FindFirstValue("sub"), out accountId) && accountId > 0;
}
