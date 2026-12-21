using HIS.BLL.DTOs;
using HIS.BLL.Security;
using HIS.Domain;

namespace HIS.WinForms;

public sealed class UserSession
{
    public static UserSession? Current { get; private set; }

    private HashSet<string> _permissions = new(StringComparer.OrdinalIgnoreCase);

    public AuthResponse? User { get; private set; }

    public bool IsAuthenticated => User != null;

    public int AccountId => User?.AccountId ?? 0;

    public string Username => User?.Username ?? string.Empty;

    public string FullName => string.IsNullOrWhiteSpace(User?.FullName)
        ? Username
        : User!.FullName!;

    public string RoleCode => User?.Role ?? string.Empty;

    public string RoleName => RolePermissions.GetRoleDisplayName(RoleCode, Username);

    public int? DepartmentId => User?.DepartmentId;

    public string? DepartmentName => User?.DepartmentName;

    public DepartmentType? DepartmentType => User?.DepartmentType;

    public bool IsParaclinicalDepartment => DepartmentType == HIS.Domain.DepartmentType.Paraclinical;

    public bool IsAdmin => string.Equals(RoleCode, RolePermissions.AdminRole, StringComparison.OrdinalIgnoreCase);

    public bool IsDepartmentHead => string.Equals(RoleCode, RolePermissions.DepartmentHeadRole, StringComparison.OrdinalIgnoreCase);

    public bool IsDoctor => string.Equals(RoleCode, RolePermissions.DoctorRole, StringComparison.OrdinalIgnoreCase);

    public bool IsNurse => string.Equals(RoleCode, RolePermissions.NurseRole, StringComparison.OrdinalIgnoreCase);

    public bool IsCashierAccount => RolePermissions.IsCashierAccount(RoleCode, Username);

    public IReadOnlyCollection<string> Permissions => _permissions;

    public UserSession()
    {
        Current = this;
    }

    public void SignIn(AuthResponse user)
    {
        User = user;
        _permissions = new HashSet<string>(
            RolePermissions.For(user.Role, user.Username),
            StringComparer.OrdinalIgnoreCase);
        Current = this;
    }

    public void SignOut()
    {
        User = null;
        _permissions.Clear();
        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }
    }

    public bool Can(string module) => _permissions.Contains(module);
}
