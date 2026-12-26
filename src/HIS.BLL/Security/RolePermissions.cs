namespace HIS.BLL.Security;

public static class RolePermissions
{
    public const string Dashboard = "dashboard";
    public const string Reception = "reception";
    public const string Patients = "patients";
    public const string Examination = "examination";
    public const string Nurse = "nurse";
    public const string Cashier = "cashier";
    public const string Scheduling = "scheduling";
    public const string Inpatient = "inpatient";
    public const string Pharmacy = "pharmacy";
    public const string Reports = "reports";
    public const string Admin = "admin";
    public const string Staff = "staff";
    public const string Department = "department";
    public const string Catalog = "catalog";

    public const string AdminRole = "ADMIN";
    public const string DepartmentHeadRole = "DEPARTMENT_HEAD";
    public const string DoctorRole = "DOCTOR";
    public const string NurseRole = "NURSE";
    public const string CashierRole = "CASHIER";
    public const string PatientRole = "PATIENT";

    private static readonly string[] AdminModules =
    [
        Dashboard, Reception, Patients, Examination, Nurse, Inpatient, Cashier, Scheduling,
        Reports, Admin, Staff, Department, Catalog
    ];

    private static readonly string[] DepartmentHeadModules =
    [
        Dashboard, Patients, Examination, Inpatient, Scheduling
    ];

    private static readonly string[] DoctorModules =
    [
        Patients, Examination, Inpatient, Scheduling
    ];

    // NURSE phụ trách Tiếp đón + Điều dưỡng + Nội trú + Hồ sơ trong khoa (Thu ngân tách riêng sang CASHIER).
    private static readonly string[] NurseModules =
    [
        Reception, Nurse, Inpatient, Patients
    ];

    // Role CASHIER chuyên Thu ngân / Kế toán (tách khỏi NURSE, không có quyền Điều dưỡng/Lễ tân).
    private static readonly string[] CashierAccountModules =
    [
        Cashier
    ];

    // Tài khoản bệnh nhân chỉ dùng cho cổng Web, không có quyền trong ứng dụng WinForms.
    private static readonly string[] NoModules = [];

    public static bool IsStaffRole(string? roleCode) =>
        roleCode?.Trim().ToUpperInvariant() is AdminRole or DepartmentHeadRole or DoctorRole or NurseRole or CashierRole;

    public static bool IsCashierAccount(string? roleCode, string? username = null) =>
        string.Equals(roleCode?.Trim(), CashierRole, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> For(string? roleCode, string? username = null)
    {
        var normalized = roleCode?.Trim().ToUpperInvariant();
        return normalized switch
        {
            AdminRole => AdminModules,
            DepartmentHeadRole => DepartmentHeadModules,
            DoctorRole => DoctorModules,
            NurseRole => NurseModules,
            CashierRole => CashierAccountModules,
            _ => NoModules
        };
    }

    public static string GetRoleDisplayName(string? roleCode, string? username = null)
    {
        var normalized = roleCode?.Trim().ToUpperInvariant();
        return normalized switch
        {
            AdminRole => "Quản trị viên",
            DepartmentHeadRole => "Trưởng khoa",
            DoctorRole => "Bác sĩ",
            NurseRole => "Điều dưỡng / Lễ tân",
            CashierRole => "Thu ngân / Kế toán",
            PatientRole => "Bệnh nhân",
            _ => roleCode ?? string.Empty
        };
    }
}
