namespace HIS.BLL.DTOs;

public record StaffListItemDto(
    int Id,
    string Username,
    string FullName,
    string RoleName,
    string RoleCode,
    bool IsActive,
    int? DepartmentId = null,
    string? DepartmentName = null,
    string? Specialty = null,
    string? LicenseNumber = null,
    DateTime? LockedUntil = null,
    int FailedLoginCount = 0);

public record RoleOptionDto(int Id, string Code, string Name);

