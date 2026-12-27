using HIS.BLL.Security;
using HIS.Domain;

namespace HIS.WinForms.Navigation;

/// <summary>
/// Trung tâm điều phối cây điều hướng Classic theo Vai trò (Role) và Loại khoa (DepartmentType).
/// Khi thêm loại khoa mới, chỉ cần đăng ký bổ sung cấu hình tại đây.
/// </summary>
public static class DepartmentNavigationBuilder
{
    public static IReadOnlyList<AdminNavGroup> BuildGroups(
        UserSession? session,
        IServiceProvider? serviceProvider)
    {
        var roleCode = session?.RoleCode?.Trim().ToUpperInvariant() ?? string.Empty;
        var deptType = session?.DepartmentType ?? DepartmentType.Clinical;

        return roleCode switch
        {
            RolePermissions.AdminRole => AdminNavigation.BuildGroups(session, serviceProvider),
            RolePermissions.DepartmentHeadRole => DepartmentHeadNavigation.BuildGroups(session, serviceProvider, deptType),
            RolePermissions.DoctorRole => DoctorNavigation.BuildGroups(session, serviceProvider, deptType),
            RolePermissions.NurseRole or RolePermissions.CashierRole => NurseNavigation.BuildGroups(session, serviceProvider),
            _ => Array.Empty<AdminNavGroup>()
        };
    }
}
