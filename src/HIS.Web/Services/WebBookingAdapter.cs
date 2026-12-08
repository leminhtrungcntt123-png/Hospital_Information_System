using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.Web.Services;

public sealed record BookingDepartmentDto(int Id, string Name, string? Description, int SlotsThisWeek);

public sealed record BookingDayDto(DateOnly Date, string State);

public sealed record BookingShiftDto(
    string Key,
    string Label,
    string TimeRange,
    int SlotsLeft,
    string Status,
    int? DoctorId,
    string? DoctorName,
    string? DoctorTitle,
    string? RoomName)
{
    public bool IsSelectable => SlotsLeft > 0;
}

public static class WebBookingExtensions
{
    public static string ToPatientCode(this int id) => $"BN{id:D6}";
}

public interface IWebBookingService
{
    Task<List<BookingDepartmentDto>> GetActiveDepartmentsAsync();
    Task<BookingDepartmentDto?> GetDepartmentByIdAsync(int departmentId);
    Task<List<BookingDayDto>> GetDaysAsync(int departmentId, DateOnly from, int days);
    Task<List<BookingShiftDto>> GetShiftsAsync(int departmentId, DateOnly date);
    Task<Patient> CreatePatientAsync(int accountId, string fullName, DateOnly dob, string? gender, string phone);
    Task<decimal> GetExaminationFeeAsync(int departmentId);
    Task<Appointment> CreateAppointmentAsync(int patientId, int departmentId, DateOnly date, string shiftKey);
    Task<List<Patient>> GetPatientsByAccountIdAsync(int accountId);
}

public sealed class WebBookingService : IWebBookingService
{
    private readonly AppDbContext _db;

    public WebBookingService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<BookingDepartmentDto>> GetActiveDepartmentsAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var weekEnd = today.AddDays(6);

        var departments = await _db.Departments
            .AsNoTracking()
            .OrderBy(d => d.Name)
            .ToListAsync();

        var slotCounts = await _db.AppointmentSlots
            .AsNoTracking()
            .Where(s => s.Schedule != null
                && s.Schedule.WorkDate >= today
                && s.Schedule.WorkDate <= weekEnd
                && s.BookedCount < s.Capacity)
            .GroupBy(s => s.Schedule!.DepartmentId)
            .Select(g => new { DepartmentId = g.Key, Remaining = g.Sum(x => x.Capacity - x.BookedCount) })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Remaining);

        return departments
            .Select(d => new BookingDepartmentDto(
                d.Id,
                d.Name,
                d.Description,
                slotCounts.GetValueOrDefault(d.Id, 0)))
            .ToList();
    }

    public async Task<BookingDepartmentDto?> GetDepartmentByIdAsync(int departmentId)
    {
        var list = await GetActiveDepartmentsAsync();
        return list.FirstOrDefault(d => d.Id == departmentId);
    }

    public async Task<List<BookingDayDto>> GetDaysAsync(int departmentId, DateOnly from, int days)
    {
        var to = from.AddDays(Math.Max(0, days - 1));
        var schedules = await _db.DoctorSchedules
            .AsNoTracking()
            .Where(s => s.DepartmentId == departmentId
                && s.WorkDate >= from
                && s.WorkDate <= to
                && s.Status == DoctorScheduleStatus.Approved)
            .Select(s => new
            {
                s.WorkDate,
                HasFree = s.AppointmentSlots.Any(slot => slot.BookedCount < slot.Capacity)
            })
            .ToListAsync();

        var result = new List<BookingDayDto>(days);
        for (int i = 0; i < days; i++)
        {
            var d = from.AddDays(i);
            var daySchedules = schedules.Where(s => s.WorkDate == d).ToList();
            var state = daySchedules.Count == 0
                ? "off"
                : (daySchedules.Any(s => s.HasFree) ? "open" : "full");
            result.Add(new BookingDayDto(d, state));
        }

        return result;
    }

    public async Task<List<BookingShiftDto>> GetShiftsAsync(int departmentId, DateOnly date)
    {
        var schedules = await _db.DoctorSchedules
            .AsNoTracking()
            .Include(s => s.Doctor)
            .Include(s => s.Room)
            .Include(s => s.AppointmentSlots)
            .Where(s => s.DepartmentId == departmentId
                && s.WorkDate == date
                && s.Status == DoctorScheduleStatus.Approved)
            .ToListAsync();

        return schedules
            .Select(s =>
            {
                var left = s.AppointmentSlots.Sum(slot => Math.Max(0, slot.Capacity - slot.BookedCount));
                var key = s.Shift.ToString().ToLowerInvariant();
                var label = s.Shift switch
                {
                    ExamShift.Morning => "Buổi sáng",
                    ExamShift.Afternoon => "Buổi chiều",
                    _ => "Buổi tối"
                };
                var timeRange = $"{s.StartTime:HH:mm} - {s.EndTime:HH:mm}";
                return new BookingShiftDto(
                    key,
                    label,
                    timeRange,
                    left,
                    left > 0 ? "open" : "full",
                    s.DoctorId,
                    s.Doctor.FullName,
                    s.Doctor.Specialty,
                    s.Room?.RoomName);
            })
            .ToList();
    }

    public async Task<Patient> CreatePatientAsync(int accountId, string fullName, DateOnly dob, string? gender, string phone)
    {
        var parsedGender = Enum.TryParse<Gender>(gender, true, out var g) ? g : Gender.Other;
        var patient = new Patient
        {
            FullName = fullName,
            DateOfBirth = dob,
            Gender = parsedGender,
            PhoneNumber = phone,
            CreatedAt = DateTime.UtcNow
        };

        _db.Patients.Add(patient);
        await _db.SaveChangesAsync();

        _db.AccountPatientProfiles.Add(new AccountPatientProfile
        {
            AccountId = accountId,
            PatientId = patient.Id,
            Relationship = PatientRelationship.Self,
            Status = LinkStatus.Active,
            CanViewRecords = true,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        return patient;
    }

    public async Task<decimal> GetExaminationFeeAsync(int departmentId)
    {
        var svc = await _db.Services
            .AsNoTracking()
            .Where(s => s.IsActive && s.ServiceTypeId == 1)
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync();
        return svc?.Price ?? 150000m;
    }

    public async Task<Appointment> CreateAppointmentAsync(int patientId, int departmentId, DateOnly date, string shiftKey)
    {
        var slot = await _db.AppointmentSlots
            .Include(s => s.Schedule)
            .Where(s => s.Schedule != null
                && s.Schedule.DepartmentId == departmentId
                && s.Schedule.WorkDate == date
                && s.BookedCount < s.Capacity)
            .OrderBy(s => s.StartTime)
            .FirstOrDefaultAsync();

        if (slot == null)
            throw new InvalidOperationException("Không còn khung giờ trống cho ca đã chọn.");

        var statusId = await _db.AppointmentStatuses
            .AsNoTracking()
            .Where(st => st.Code == "CONFIRMED")
            .Select(st => st.Id)
            .FirstOrDefaultAsync();
        if (statusId == 0) statusId = 1;

        var appointment = new Appointment
        {
            PatientId = patientId,
            SlotId = slot.Id,
            DepartmentId = departmentId,
            DoctorId = slot.DoctorId,
            RoomId = slot.RoomId,
            StatusId = statusId,
            AppointmentCode = $"LH{DateTime.UtcNow:yyyyMMddHHmmssfff}",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        slot.BookedCount += 1;
        _db.Appointments.Add(appointment);
        await _db.SaveChangesAsync();
        return appointment;
    }

    public async Task<List<Patient>> GetPatientsByAccountIdAsync(int accountId)
    {
        return await _db.AccountPatientProfiles
            .AsNoTracking()
            .Where(ap => ap.AccountId == accountId)
            .Select(ap => ap.Patient)
            .ToListAsync();
    }
}
