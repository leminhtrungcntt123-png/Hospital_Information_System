using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;

namespace HIS.BLL.Services;

public partial class StaffService : IStaffService
{
    private readonly AppDbContext _context;
    private readonly IDoctorService _doctorService;
    private readonly TimeProvider _adminClock;
    private readonly TimeProvider _timeProvider;

    public StaffService(AppDbContext context, IDoctorService doctorService, TimeProvider? adminClock = null)
    {
        _context = context;
        _doctorService = doctorService;
        _adminClock = adminClock ?? TimeProvider.System;
        _timeProvider = _adminClock;
    }

    // Lấy danh sách tài khoản nhân sự và vai trò tương ứng trong hệ thống
    public async Task<IReadOnlyList<StaffListItemDto>> GetStaffAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Accounts
            .AsNoTracking()
            .OrderBy(a => a.Role.Name)
            .ThenBy(a => a.Username)
            .Select(a => new StaffListItemDto(
                a.Id,
                a.Username,
                a.Role.Code == "DOCTOR" && a.Doctor != null ? a.Doctor.FullName
                    : a.Role.Code == "NURSE" && a.Nurse != null ? a.Nurse.FullName
                    : a.Role.Code == "DEPARTMENT_HEAD" && a.DepartmentHead != null ? a.DepartmentHead.FullName
                    : a.Doctor != null ? a.Doctor.FullName
                    : a.Nurse != null ? a.Nurse.FullName
                    : a.DepartmentHead != null ? a.DepartmentHead.FullName
                    : a.PatientLinks.Where(l => l.Relationship == PatientRelationship.Self).Select(l => l.Patient.FullName).FirstOrDefault() ?? a.Username,
                a.Role.Name,
                a.Role.Code,
                a.IsActive,
                a.Role.Code == "DOCTOR" && a.Doctor != null ? a.Doctor.DepartmentId
                    : a.Role.Code == "NURSE" && a.Nurse != null ? a.Nurse.DepartmentId
                    : a.Role.Code == "DEPARTMENT_HEAD" && a.DepartmentHead != null ? a.DepartmentHead.DepartmentId
                    : null,
                a.Role.Code == "DOCTOR" && a.Doctor != null ? a.Doctor.Department.Name
                    : a.Role.Code == "NURSE" && a.Nurse != null && a.Nurse.Department != null ? a.Nurse.Department.Name
                    : a.Role.Code == "DEPARTMENT_HEAD" && a.DepartmentHead != null ? a.DepartmentHead.Department.Name
                    : null,
                a.Doctor != null ? a.Doctor.Specialty : null,
                a.Doctor != null ? a.Doctor.LicenseNumber : null,
                a.LockedUntil,
                a.FailedLoginCount))
            .ToListAsync(cancellationToken);
    }

    // Lấy danh sách các vai trò trong hệ thống
    public async Task<IReadOnlyList<RoleOptionDto>> GetRolesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Roles
            .AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleOptionDto(r.Id, r.Code, r.Name))
            .ToListAsync(cancellationToken);
    }

    // Thêm mới tài khoản nhân sự
    public async Task<StaffListItemDto> CreateStaffAsync(
        string username,
        string password,
        string fullName,
        int roleId,
        bool isActive = true,
        int? departmentId = null,
        string? specialty = null,
        string? licenseNumber = null,
        int? actorId = null,
        CancellationToken cancellationToken = default)
    {
        if (actorId.HasValue)
            await AdminRules.RequireAdminAsync(_context, actorId.Value, cancellationToken);

        if (string.IsNullOrWhiteSpace(username))
            throw new AdminOperationException("Tên đăng nhập không được để trống.");
        if (string.IsNullOrWhiteSpace(password))
            throw new AdminOperationException("Mật khẩu không được để trống.");
        if (System.Text.Encoding.UTF8.GetByteCount(password) > 72)
            throw new AdminOperationException("Mật khẩu không vượt quá 72 byte UTF-8.");
        if (string.IsNullOrWhiteSpace(fullName))
            throw new AdminOperationException("Họ và tên không được để trống.");

        var trimmedUsername = username.Trim().ToLowerInvariant();
        if (await _context.Accounts.AnyAsync(a => a.Username.ToLower() == trimmedUsername, cancellationToken))
            throw new AdminOperationException($"Tên đăng nhập '{trimmedUsername}' đã được sử dụng.");

        var role = await _context.Roles.FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken)
            ?? throw new AdminOperationException("Vai trò được chọn không tồn tại.");

        Department? selectedDept = null;
        bool requiresDept = role.Code is "DOCTOR" or "NURSE" or "DEPARTMENT_HEAD";
        if (requiresDept)
        {
            if (!departmentId.HasValue || departmentId.Value <= 0)
                throw new AdminOperationException("Vui lòng chọn khoa chuyên môn cho vai trò này.");

            selectedDept = await _context.Departments.FirstOrDefaultAsync(d => d.Id == departmentId.Value, cancellationToken)
                ?? throw new AdminOperationException("Khoa chuyên môn được chọn không tồn tại.");
        }

        if (role.Code == "DEPARTMENT_HEAD")
        {
            bool hasActiveHead = await _context.DepartmentHeads.AnyAsync(
                h => h.DepartmentId == selectedDept!.Id && h.Account.IsActive && h.Account.Role.Code == "DEPARTMENT_HEAD",
                cancellationToken);
            if (hasActiveHead)
                throw new AdminOperationException($"Khoa '{selectedDept!.Name}' đã có trưởng khoa phụ trách.");
        }

        var now = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        var trimmedFullName = fullName.Trim();
        var trimmedSpecialty = string.IsNullOrWhiteSpace(specialty) ? null : specialty.Trim();
        var trimmedLicense = string.IsNullOrWhiteSpace(licenseNumber) ? null : licenseNumber.Trim();

        if (role.Code == "DOCTOR" && trimmedLicense != null)
        {
            bool licenseTaken = await _context.Doctors.AnyAsync(d => d.LicenseNumber == trimmedLicense, cancellationToken);
            if (licenseTaken)
                throw new AdminOperationException($"Số chứng chỉ hành nghề '{trimmedLicense}' đã được sử dụng.");
        }

        var account = new Account
        {
            Username = trimmedUsername,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RoleId = roleId,
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Accounts.Add(account);

        if (role.Code == "DOCTOR")
        {
            _context.Doctors.Add(new Doctor
            {
                Account = account,
                FullName = trimmedFullName,
                DepartmentId = selectedDept!.Id,
                Specialty = trimmedSpecialty,
                LicenseNumber = trimmedLicense
            });
        }
        else if (role.Code == "NURSE")
        {
            _context.Nurses.Add(new Nurse
            {
                Account = account,
                FullName = trimmedFullName,
                DepartmentId = selectedDept!.Id
            });
        }
        else if (role.Code == "DEPARTMENT_HEAD")
        {
            _context.DepartmentHeads.Add(new DepartmentHead
            {
                Account = account,
                FullName = trimmedFullName,
                DepartmentId = selectedDept!.Id
            });
        }

        await _context.SaveChangesAsync(cancellationToken);

        if (actorId.HasValue)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorId.Value,
                Action = "ADMIN_CREATE_STAFF",
                OccurredAt = now
            });
            await _context.SaveChangesAsync(cancellationToken);
        }

        return new StaffListItemDto(
            account.Id,
            account.Username,
            trimmedFullName,
            role.Name,
            role.Code,
            account.IsActive,
            selectedDept?.Id,
            selectedDept?.Name,
            role.Code == "DOCTOR" ? trimmedSpecialty : null,
            role.Code == "DOCTOR" ? trimmedLicense : null,
            account.LockedUntil,
            account.FailedLoginCount);
    }

    // Cập nhật thông tin tài khoản nhân sự
    public async Task<StaffListItemDto> UpdateStaffAsync(
        int id,
        string? password,
        string fullName,
        int roleId,
        bool isActive,
        int? departmentId = null,
        string? specialty = null,
        string? licenseNumber = null,
        int? actorId = null,
        CancellationToken cancellationToken = default)
    {
        if (actorId.HasValue)
            await AdminRules.RequireAdminAsync(_context, actorId.Value, cancellationToken);

        if (string.IsNullOrWhiteSpace(fullName))
            throw new AdminOperationException("Họ và tên không được để trống.");

        if (!string.IsNullOrWhiteSpace(password) && System.Text.Encoding.UTF8.GetByteCount(password) > 72)
            throw new AdminOperationException("Mật khẩu không vượt quá 72 byte UTF-8.");

        var account = await _context.Accounts
            .Include(a => a.Role)
            .Include(a => a.Doctor)
            .Include(a => a.Nurse)
            .Include(a => a.DepartmentHead)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new AdminOperationException($"Không tìm thấy tài khoản có mã {id}.");

        var role = await _context.Roles.FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken)
            ?? throw new AdminOperationException("Vai trò được chọn không tồn tại.");

        if (actorId.HasValue && actorId.Value == id && (!isActive || role.Code != account.Role.Code))
            throw new AdminOperationException("Không thể tự vô hiệu hóa hoặc đổi vai trò của tài khoản đang đăng nhập.");

        if (account.Role.Code == "ADMIN" && (!isActive || role.Code != "ADMIN"))
        {
            var otherActiveAdmins = await _context.Accounts.CountAsync(
                a => a.Id != id && a.IsActive && a.Role.Code == "ADMIN",
                cancellationToken);
            if (otherActiveAdmins == 0)
                throw new AdminOperationException("Không thể vô hiệu hóa hoặc đổi vai trò của quản trị viên cuối cùng.");
        }

        // Xác định khoa đích theo vai trò mới
        int? resolvedDeptId = departmentId ?? role.Code switch
        {
            "DOCTOR" => account.Doctor?.DepartmentId,
            "NURSE" => account.Nurse?.DepartmentId,
            "DEPARTMENT_HEAD" => account.DepartmentHead?.DepartmentId,
            _ => null
        };

        Department? selectedDept = null;
        if (role.Code is "DOCTOR" or "NURSE" or "DEPARTMENT_HEAD")
        {
            if (!resolvedDeptId.HasValue || resolvedDeptId.Value <= 0)
                throw new AdminOperationException("Vui lòng chọn khoa chuyên môn cho vai trò này.");

            selectedDept = await _context.Departments.FirstOrDefaultAsync(d => d.Id == resolvedDeptId.Value, cancellationToken)
                ?? throw new AdminOperationException("Khoa chuyên môn được chọn không tồn tại.");
        }

        if (role.Code == "DEPARTMENT_HEAD" && isActive)
        {
            bool hasOtherHead = await _context.DepartmentHeads.AnyAsync(
                h => h.DepartmentId == selectedDept!.Id
                     && h.AccountId != id
                     && h.Account.IsActive
                     && h.Account.Role.Code == "DEPARTMENT_HEAD",
                cancellationToken);
            if (hasOtherHead)
                throw new AdminOperationException($"Khoa '{selectedDept!.Name}' đã có trưởng khoa phụ trách.");
        }

        var now = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        account.RoleId = roleId;
        account.IsActive = isActive;
        if (isActive)
        {
            account.LockedUntil = null;
            account.FailedLoginCount = 0;
        }
        account.UpdatedAt = now;

        if (!string.IsNullOrWhiteSpace(password))
        {
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
        }

        var trimmedFullName = fullName.Trim();
        var trimmedSpecialty = string.IsNullOrWhiteSpace(specialty) ? null : specialty.Trim();
        var trimmedLicense = string.IsNullOrWhiteSpace(licenseNumber) ? null : licenseNumber.Trim();

        if (role.Code == "DOCTOR" && trimmedLicense != null)
        {
            bool licenseTaken = await _context.Doctors.AnyAsync(d => d.LicenseNumber == trimmedLicense && d.AccountId != id, cancellationToken);
            if (licenseTaken)
                throw new AdminOperationException($"Số chứng chỉ hành nghề '{trimmedLicense}' đã được sử dụng.");
        }

        // Cập nhật hoặc tạo mới hồ sơ theo vai trò mà không xóa bản ghi lịch sử cũ
        if (role.Code == "DOCTOR")
        {
            if (account.Doctor != null)
            {
                account.Doctor.FullName = trimmedFullName;
                account.Doctor.DepartmentId = selectedDept!.Id;
                if (specialty != null) account.Doctor.Specialty = trimmedSpecialty;
                if (licenseNumber != null) account.Doctor.LicenseNumber = trimmedLicense;
            }
            else
            {
                _context.Doctors.Add(new Doctor
                {
                    AccountId = account.Id,
                    FullName = trimmedFullName,
                    DepartmentId = selectedDept!.Id,
                    Specialty = trimmedSpecialty,
                    LicenseNumber = trimmedLicense
                });
            }
        }
        else if (role.Code == "NURSE")
        {
            if (account.Nurse != null)
            {
                account.Nurse.FullName = trimmedFullName;
                account.Nurse.DepartmentId = selectedDept!.Id;
            }
            else
            {
                _context.Nurses.Add(new Nurse
                {
                    AccountId = account.Id,
                    FullName = trimmedFullName,
                    DepartmentId = selectedDept!.Id
                });
            }
        }
        else if (role.Code == "DEPARTMENT_HEAD")
        {
            if (account.DepartmentHead != null)
            {
                account.DepartmentHead.FullName = trimmedFullName;
                account.DepartmentHead.DepartmentId = selectedDept!.Id;
            }
            else
            {
                _context.DepartmentHeads.Add(new DepartmentHead
                {
                    AccountId = account.Id,
                    FullName = trimmedFullName,
                    DepartmentId = selectedDept!.Id
                });
            }
        }

        if (actorId.HasValue)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorId.Value,
                Action = "ADMIN_UPDATE_STAFF",
                OccurredAt = now
            });
        }

        await _context.SaveChangesAsync(cancellationToken);

        return new StaffListItemDto(
            account.Id,
            account.Username,
            trimmedFullName,
            role.Name,
            role.Code,
            account.IsActive,
            selectedDept?.Id,
            selectedDept?.Name,
            role.Code == "DOCTOR" ? (account.Doctor?.Specialty ?? trimmedSpecialty) : null,
            role.Code == "DOCTOR" ? (account.Doctor?.LicenseNumber ?? trimmedLicense) : null,
            account.LockedUntil,
            account.FailedLoginCount);
    }

    // Xóa tài khoản nhân sự
    public async Task<bool> DeleteStaffAsync(int id, int? actorId = null, CancellationToken cancellationToken = default)
    {
        if (actorId.HasValue)
        {
            await AdminRules.RequireAdminAsync(_context, actorId.Value, cancellationToken);
            if (actorId.Value == id)
                throw new AdminOperationException("Không thể vô hiệu hóa tài khoản đang đăng nhập.");
        }

        var account = await _context.Accounts
            .Include(a => a.Role)
            .Include(a => a.Doctor)
            .Include(a => a.Nurse)
            .Include(a => a.DepartmentHead)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

        if (account == null) return false;

        if (account.Username.Equals("admin", StringComparison.OrdinalIgnoreCase))
            throw new AdminOperationException("Không thể xóa tài khoản quản trị viên mặc định (admin).");

        if (account.Role.Code == "ADMIN")
        {
            var otherActiveAdmins = await _context.Accounts.CountAsync(
                a => a.Id != id && a.IsActive && a.Role.Code == "ADMIN",
                cancellationToken);
            if (otherActiveAdmins == 0)
                throw new AdminOperationException("Không thể ngừng hoạt động quản trị viên cuối cùng.");
        }

        var now = DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Unspecified);
        account.IsActive = false;
        account.UpdatedAt = now;
        if (actorId.HasValue)
        {
            _context.AccessLogs.Add(new AccessLog
            {
                AccountId = actorId.Value,
                Action = "ADMIN_DEACTIVATE_ACCOUNT",
                OccurredAt = now
            });
        }
        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    // Lấy danh sách bác sĩ (ủy quyền cho DoctorService)
    public Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default)
        => _doctorService.GetDoctorsAsync(cancellationToken);
}
