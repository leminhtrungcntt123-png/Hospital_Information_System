using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.DTOs
{
    public sealed record AuthUserDto(
        int AccountId,
        string Username,
        string RoleCode,
        string RoleName,
        string DisplayName,
        IReadOnlyList<string> Permissions);

    public sealed class LoginResult
    {
        public bool Succeeded { get; private init; }
        public string? ErrorMessage { get; private init; }
        public AuthUserDto? User { get; private init; }

        public static LoginResult Success(AuthUserDto user) => new() { Succeeded = true, User = user };
        public static LoginResult Fail(string message) => new() { ErrorMessage = message };
    }

    public class BookingDepartmentDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int SlotsThisWeek { get; set; }
    }

    public class BookingDayDto
    {
        public DateOnly Date { get; set; }
        public string State { get; set; } = "available";
    }

    public class BookingShiftDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string TimeRange { get; set; } = string.Empty;
        public int SlotsLeft { get; set; }
        public string Status { get; set; } = "AVAILABLE";
        public bool IsSelectable => Status == "AVAILABLE" && SlotsLeft > 0;
        public int? DoctorId { get; set; }
        public string? DoctorName { get; set; }
        public string? DoctorTitle { get; set; }
        public string? RoomName { get; set; }
    }

    public class DashboardStatsDto
    {
        public int TotalPatients { get; set; }
        public int TotalDoctors { get; set; }
        public int TotalDepartments { get; set; }
        public int TodayAppointments { get; set; }
    }

    public record TodayAppointmentItemDto(
        string AppointmentCode,
        string PatientName,
        DateTime StartTime,
        string StatusName,
        string BookingChannel);

    public record PatientListItemDto(
        int Id,
        string FullName,
        DateOnly DateOfBirth,
        string Gender,
        string PhoneNumber,
        string NationalId,
        string Address,
        string InsuranceCardNumber);

    public sealed record ReceptionCountsDto(int Waiting, int Received, int Scheduled, int Cancelled);

    public sealed record ReceptionItemDto(
        int AppointmentId,
        string AppointmentCode,
        int PatientId,
        string PatientCode,
        string PatientName,
        string Gender,
        DateOnly DateOfBirth,
        string InsuranceCardNumber,
        string DepartmentName,
        string DoctorName,
        string StatusCode,
        string StatusName,
        DateTime AppointmentTime,
        string BookingChannel,
        string VisitType,
        int PriorityLevel,
        string PriorityLabel,
        string QueueNumber,
        string Reason);

    public sealed record ReceptionPatientDto(
        int PatientId,
        string PatientCode,
        string FullName,
        DateOnly DateOfBirth,
        string Gender,
        string PhoneNumber,
        string NationalId,
        string Address,
        string InsuranceCardNumber);

    public sealed record DepartmentOptionDto(int Id, string Name);
    public sealed record DoctorOptionDto(int Id, int DepartmentId, string Name, string Specialty);

    public class GenerateSlotsRequestDto
    {
        public DateOnly FromDate { get; set; }
        public DateOnly ToDate { get; set; }
        public int? DepartmentId { get; set; }
        public int? DoctorId { get; set; }
    }

    public class GenerateSlotsResultDto
    {
        public bool IsSuccess { get; set; }
        public int TotalGenerated { get; set; }
        public int TotalSkippedExisting { get; set; }
        public int TotalSkippedExceptions { get; set; }
        public int TotalDaysProcessed { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class SlotSearchFilterDto
    {
        public int? DepartmentId { get; set; }
        public int? DoctorId { get; set; }
        public DateOnly Date { get; set; }
        public string? Shift { get; set; }
    }

    public class AppointmentSlotDto
    {
        public int Id { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? Specialty { get; set; }
        public int RoomId { get; set; }
        public string RoomName { get; set; } = string.Empty;
        public string RoomNumber { get; set; } = string.Empty;
        public int DepartmentId { get; set; }
        public string DepartmentName { get; set; } = string.Empty;
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public string TimeRangeText => $"{StartTime:HH:mm} - {EndTime:HH:mm}";
        public int Capacity { get; set; }
        public int BookedCount { get; set; }
        public int AvailableCount => Math.Max(0, Capacity - BookedCount);
        public string Status { get; set; } = "AVAILABLE";
        public bool IsAvailable => Status == "AVAILABLE" && BookedCount < Capacity;
    }
}

namespace HIS.BLL.Interfaces
{
    public interface IAdminService
    {
        Task<DashboardStatsDto> GetDashboardStatsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PatientListItemDto>> GetPatientsAsync(string? search = null, int limit = 100, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TodayAppointmentItemDto>> GetTodayAppointmentsAsync(CancellationToken cancellationToken = default);
    }

    public interface IAppointmentService
    {
        Task<IEnumerable<Appointment>> GetAllAppointmentsAsync();
        Task<Appointment?> GetAppointmentByIdAsync(int id);
    }

    public interface IAuthService
    {
        Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken = default);
        Task LogoutAsync(int accountId, CancellationToken cancellationToken = default);
    }

    public interface IBookingService
    {
        Task<List<BookingDepartmentDto>> GetActiveDepartmentsAsync();
        Task<BookingDepartmentDto?> GetDepartmentByIdAsync(int id);
        Task<List<BookingDayDto>> GetDaysAsync(int departmentId, DateOnly from, int count);
        Task<List<BookingShiftDto>> GetShiftsAsync(int departmentId, DateOnly date);
        Task<IEnumerable<Patient>> GetPatientsByAccountIdAsync(int accountId);
        Task<Patient> CreatePatientAsync(int accountId, string fullName, DateOnly dateOfBirth, string? gender, string phone, CancellationToken cancellationToken = default);
        Task<decimal> GetExaminationFeeAsync(int departmentId);
        Task<Appointment> CreateAppointmentAsync(int patientId, int departmentId, DateOnly date, string shiftKey);
    }

    public interface IDashboardService
    {
        Task<DashboardStatsDto> GetDashboardStatsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TodayAppointmentItemDto>> GetTodayAppointmentsAsync(CancellationToken cancellationToken = default);
    }

    public interface IDepartmentService
    {
        Task<IReadOnlyList<DepartmentListItemDto>> GetDepartmentsAsync(CancellationToken cancellationToken = default);
        Task<DepartmentListItemDto> CreateDepartmentAsync(string name, string? description, CancellationToken cancellationToken = default);
        Task<DepartmentListItemDto> UpdateDepartmentAsync(int id, string name, string? description, CancellationToken cancellationToken = default);
        Task<bool> DeleteDepartmentAsync(int id, CancellationToken cancellationToken = default);
    }

    public interface IDoctorService
    {
        Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default);
    }

    public interface IPatientService
    {
        Task<IReadOnlyList<PatientListItemDto>> GetPatientsAsync(string? search = null, int limit = 100, CancellationToken cancellationToken = default);
    }

    public sealed class CreateReceptionRequest
    {
        public int? PatientId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public DateOnly DateOfBirth { get; set; }
        public string Gender { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public string? NationalId { get; set; }
        public string? Address { get; set; }
        public string? InsuranceCardNumber { get; set; }
        public int DepartmentId { get; set; }
        public int? DoctorId { get; set; }
        public int PriorityLevel { get; set; }
        public string? Reason { get; set; }
    }

    public sealed record CreateReceptionResult(
        int AppointmentId,
        string AppointmentCode,
        int PatientId,
        string PatientCode,
        string QueueNumber,
        bool IsNewPatient);

    public sealed record ReceptionActionResult(bool Success, string Message, string QueueNumber = "");

    public interface IReceptionService
    {
        Task<ReceptionCountsDto> GetCountsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ReceptionItemDto>> GetReceptionListAsync(ReceptionTab tab, string? search = null, CancellationToken cancellationToken = default);
        Task<ReceptionPatientDto?> FindPatientAsync(string keyword, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<DepartmentOptionDto>> GetDepartmentsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<DoctorOptionDto>> GetDoctorsAsync(int? departmentId = null, CancellationToken cancellationToken = default);
        Task<CreateReceptionResult> CreateReceptionAsync(CreateReceptionRequest request, CancellationToken cancellationToken = default);
        Task<ReceptionActionResult> CheckInAsync(int appointmentId, CancellationToken cancellationToken = default);
    }

    public interface ISchedulingService
    {
        Task<GenerateSlotsResultDto> GenerateSlotsAsync(GenerateSlotsRequestDto request, CancellationToken cancellationToken = default);
        Task<List<AppointmentSlotDto>> GetAvailableSlotsAsync(SlotSearchFilterDto filter, CancellationToken cancellationToken = default);
        Task<List<AppointmentSlotDto>> GetSlotsByDoctorAndDateAsync(int doctorId, DateOnly date, CancellationToken cancellationToken = default);
        Task<List<AppointmentSlotDto>> GetSlotsByDepartmentAndDateAsync(int departmentId, DateOnly date, CancellationToken cancellationToken = default);
    }

    public interface IStaffService
    {
        Task<IReadOnlyList<StaffListItemDto>> GetStaffAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<RoleOptionDto>> GetRolesAsync(CancellationToken cancellationToken = default);
        Task<StaffListItemDto> CreateStaffAsync(string username, string password, string fullName, int roleId, bool isActive = true, CancellationToken cancellationToken = default);
        Task<StaffListItemDto> UpdateStaffAsync(int id, string? password, string fullName, int roleId, bool isActive, CancellationToken cancellationToken = default);
        Task<bool> DeleteStaffAsync(int id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default);
    }
}

namespace HIS.BLL.Services
{
    using HIS.BLL.Security;

    public class AdminService(AppDbContext context) : IAdminService
    {
        public async Task<DashboardStatsDto> GetDashboardStatsAsync(CancellationToken cancellationToken = default) => new()
        {
            TotalPatients = await context.Patients.CountAsync(cancellationToken),
            TotalDoctors = await context.Doctors.CountAsync(cancellationToken),
            TotalDepartments = await context.Departments.CountAsync(cancellationToken),
            TodayAppointments = await context.Appointments.CountAsync(a => a.CreatedAt.Date == DateTime.Today, cancellationToken)
        };

        public async Task<IReadOnlyList<PatientListItemDto>> GetPatientsAsync(string? search = null, int limit = 100, CancellationToken cancellationToken = default)
        {
            var q = context.Patients.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                q = q.Where(p => p.FullName.Contains(term) || p.PhoneNumber.Contains(term) || (p.NationalId != null && p.NationalId.Contains(term)));
            }
            return await q.OrderByDescending(p => p.Id).Take(limit)
                .Select(p => new PatientListItemDto(p.Id, p.FullName, p.DateOfBirth, p.Gender != null ? p.Gender.ToString()! : string.Empty, p.PhoneNumber, p.NationalId ?? string.Empty, p.Address ?? string.Empty, string.Empty))
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default)
            => await context.Doctors.AsNoTracking().Include(d => d.Department)
                .Select(d => new DoctorListItemDto(d.Id, d.FullName, d.Specialty ?? string.Empty, d.Department != null ? d.Department.Name : string.Empty, d.LicenseNumber ?? string.Empty, d.AccountId))
                .ToListAsync(cancellationToken);

        public async Task<IReadOnlyList<TodayAppointmentItemDto>> GetTodayAppointmentsAsync(CancellationToken cancellationToken = default)
            => await context.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Status)
                .Where(a => a.CreatedAt.Date == DateTime.Today)
                .OrderBy(a => a.CreatedAt)
                .Select(a => new TodayAppointmentItemDto(a.AppointmentCode, a.Patient != null ? a.Patient.FullName : string.Empty, a.CreatedAt, a.Status != null ? a.Status.Name : string.Empty, a.BookingChannel.ToString()))
                .ToListAsync(cancellationToken);
    }

    public class AppointmentService(AppDbContext context) : IAppointmentService
    {
        public async Task<IEnumerable<Appointment>> GetAllAppointmentsAsync() => await context.Appointments.AsNoTracking().ToListAsync();
        public Task<Appointment?> GetAppointmentByIdAsync(int id) => context.Appointments.FindAsync(id).AsTask();
    }

    public partial class AuthService : HIS.BLL.Interfaces.IAuthService
    {
        async Task<LoginResult> HIS.BLL.Interfaces.IAuthService.LoginAsync(string username, string password, CancellationToken cancellationToken)
        {
            var res = await LoginAsync(new LoginRequest(username, password), cancellationToken);
            if (!res.IsSuccess || res.Value is null)
                return LoginResult.Fail(res.Error.Message);

            var d = res.Value;
            var perms = RolePermissions.For(d.Role).ToList();
            return LoginResult.Success(new AuthUserDto(d.AccountId, d.Username, d.Role, d.Role, d.FullName ?? d.Username, perms));
        }

        public Task LogoutAsync(int accountId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    public class BookingService(AppDbContext context) : IBookingService
    {
        public async Task<List<BookingDepartmentDto>> GetActiveDepartmentsAsync()
            => await context.Departments.AsNoTracking()
                .Select(d => new BookingDepartmentDto { Id = d.Id, Name = d.Name, Description = d.Description })
                .ToListAsync();

        public async Task<BookingDepartmentDto?> GetDepartmentByIdAsync(int id)
            => await context.Departments.AsNoTracking().Where(d => d.Id == id)
                .Select(d => new BookingDepartmentDto { Id = d.Id, Name = d.Name, Description = d.Description })
                .FirstOrDefaultAsync();

        public Task<List<BookingDayDto>> GetDaysAsync(int departmentId, DateOnly from, int count)
            => Task.FromResult(Enumerable.Range(0, count).Select(i => new BookingDayDto { Date = from.AddDays(i) }).ToList());

        public Task<List<BookingShiftDto>> GetShiftsAsync(int departmentId, DateOnly date)
            => Task.FromResult(new List<BookingShiftDto>());

        public async Task<IEnumerable<Patient>> GetPatientsByAccountIdAsync(int accountId)
            => await context.AccountPatientProfiles.AsNoTracking().Where(x => x.AccountId == accountId).Select(x => x.Patient!).ToListAsync();

        public async Task<Patient> CreatePatientAsync(int accountId, string fullName, DateOnly dateOfBirth, string? gender, string phone, CancellationToken cancellationToken = default)
        {
            var parsedGender = Enum.TryParse<Gender>(gender, true, out var g) ? g : Gender.Other;
            var patient = new Patient { FullName = fullName, DateOfBirth = dateOfBirth, Gender = parsedGender, PhoneNumber = phone };
            context.Patients.Add(patient);
            await context.SaveChangesAsync(cancellationToken);
            return patient;
        }

        public Task<decimal> GetExaminationFeeAsync(int departmentId) => Task.FromResult(150000m);

        public Task<Appointment> CreateAppointmentAsync(int patientId, int departmentId, DateOnly date, string shiftKey)
            => throw new NotSupportedException("Use IGuestBookingService or IPatientPortalService.");
    }

    public class DashboardService(IAdminService adminService) : IDashboardService
    {
        public Task<DashboardStatsDto> GetDashboardStatsAsync(CancellationToken cancellationToken = default) => adminService.GetDashboardStatsAsync(cancellationToken);
        public Task<IReadOnlyList<TodayAppointmentItemDto>> GetTodayAppointmentsAsync(CancellationToken cancellationToken = default) => adminService.GetTodayAppointmentsAsync(cancellationToken);
    }

    public partial class DepartmentService : HIS.BLL.Interfaces.IDepartmentService
    {
    }

    public partial class DoctorService : HIS.BLL.Interfaces.IDoctorService
    {
    }

    public class PatientService(IAdminService adminService) : IPatientService
    {
        public Task<IReadOnlyList<PatientListItemDto>> GetPatientsAsync(string? search = null, int limit = 100, CancellationToken cancellationToken = default) => adminService.GetPatientsAsync(search, limit, cancellationToken);
    }

    public sealed partial class ReceptionService : HIS.BLL.Interfaces.IReceptionService
    {
        public Task<ReceptionCountsDto> GetCountsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ReceptionCountsDto(0, 0, 0, 0));
        public Task<IReadOnlyList<ReceptionItemDto>> GetReceptionListAsync(ReceptionTab tab, string? search = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ReceptionItemDto>>([]);

        public async Task<ReceptionPatientDto?> FindPatientAsync(string keyword, CancellationToken cancellationToken = default)
            => await db.Patients.AsNoTracking().Where(p => p.PhoneNumber == keyword || p.NationalId == keyword || p.FullName.Contains(keyword))
                .Select(p => new ReceptionPatientDto(p.Id, $"BN-{p.Id:D6}", p.FullName, p.DateOfBirth, p.Gender != null ? p.Gender.ToString()! : string.Empty, p.PhoneNumber, p.NationalId ?? string.Empty, p.Address ?? string.Empty, string.Empty))
                .FirstOrDefaultAsync(cancellationToken);

        public async Task<IReadOnlyList<DepartmentOptionDto>> GetDepartmentsAsync(CancellationToken cancellationToken = default)
            => await db.Departments.AsNoTracking().OrderBy(d => d.Name).Select(d => new DepartmentOptionDto(d.Id, d.Name)).ToListAsync(cancellationToken);

        public async Task<IReadOnlyList<DoctorOptionDto>> GetDoctorsAsync(int? departmentId = null, CancellationToken cancellationToken = default)
            => await db.Doctors.AsNoTracking().Where(d => !departmentId.HasValue || d.DepartmentId == departmentId.Value).OrderBy(d => d.FullName)
                .Select(d => new DoctorOptionDto(d.Id, d.DepartmentId, d.FullName, d.Specialty ?? string.Empty)).ToListAsync(cancellationToken);

        public Task<CreateReceptionResult> CreateReceptionAsync(CreateReceptionRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("Use IReceptionService in HIS.BLL.Services.Interfaces.");

        public Task<ReceptionActionResult> CheckInAsync(int appointmentId, CancellationToken cancellationToken = default)
            => Task.FromResult(new ReceptionActionResult(false, "Use HIS.BLL.Services.Interfaces.IReceptionService."));
    }

    public class SchedulingService : ISchedulingService
    {
        public Task<GenerateSlotsResultDto> GenerateSlotsAsync(GenerateSlotsRequestDto request, CancellationToken cancellationToken = default)
            => Task.FromResult(new GenerateSlotsResultDto { IsSuccess = false, Message = "Use HIS.BLL.Services.Interfaces.ISchedulingService." });
        public Task<List<AppointmentSlotDto>> GetAvailableSlotsAsync(SlotSearchFilterDto filter, CancellationToken cancellationToken = default) => Task.FromResult(new List<AppointmentSlotDto>());
        public Task<List<AppointmentSlotDto>> GetSlotsByDoctorAndDateAsync(int doctorId, DateOnly date, CancellationToken cancellationToken = default) => Task.FromResult(new List<AppointmentSlotDto>());
        public Task<List<AppointmentSlotDto>> GetSlotsByDepartmentAndDateAsync(int departmentId, DateOnly date, CancellationToken cancellationToken = default) => Task.FromResult(new List<AppointmentSlotDto>());
    }

    public partial class StaffService : HIS.BLL.Interfaces.IStaffService
    {
    }
}
