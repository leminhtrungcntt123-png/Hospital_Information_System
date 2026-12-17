using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using HIS.WinForms.Pages.DepartmentHeadClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Tiện ích dùng chung cho các trang Classic của vai trò Bác sĩ.
/// </summary>
internal static class DoctorPageHelper
{
    public sealed record DoctorContext(int DoctorId, int DepartmentId, string FullName, string Specialty, string DepartmentName);

    /// <summary>
    /// Tra cứu thông tin bác sĩ và mã khoa từ mã tài khoản đang đăng nhập.
    /// </summary>
    public static async Task<DoctorContext?> ResolveDoctorContextAsync(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        int actorId,
        IDepartmentService? departmentCatalog = null)
    {
        if (doctorService == null || actorId <= 0) return null;

        var doctors = await doctorService.GetDoctorsAsync();
        var doc = doctors.FirstOrDefault(d => d.AccountId == actorId);
        if (doc == null) return null;

        int deptId = 0;
        if (departmentCatalog != null)
        {
            var departments = await departmentCatalog.GetDepartmentsAsync();
            deptId = departments.FirstOrDefault(d =>
                string.Equals(d.Name, doc.DepartmentName, StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
        }

        if (deptId <= 0 && deptService != null)
        {
            var periods = await deptService.GetSchedulingPeriodsAsync(null);
            deptId = periods.FirstOrDefault(p =>
                p.DepartmentId.HasValue &&
                string.Equals(p.DepartmentName, doc.DepartmentName, StringComparison.OrdinalIgnoreCase))?.DepartmentId ?? 0;

            if (deptId <= 0)
            {
                try
                {
                    deptId = await deptService.ResolveDepartmentIdByAccountIdAsync(actorId);
                }
                catch
                {
                    // Tài khoản bác sĩ thường không nằm trong bảng department_heads.
                }
            }
        }

        return new DoctorContext(doc.Id, deptId, doc.FullName, doc.Specialty, doc.DepartmentName);
    }

    public static Task RunExclusiveAsync(Control owner, SemaphoreSlim gate, Func<Task> action, Label? statusLabel = null)
        => DepartmentHeadPageHelper.RunExclusiveAsync(owner, gate, action, statusLabel);

    public static bool TryGetSelectedRowId(DataGridView grid, string columnName, out int id)
        => DepartmentHeadPageHelper.TryGetSelectedRowId(grid, columnName, out id);

    public static ClassicPageShell BuildListShell(
        string title,
        string subtitle,
        Control[] toolbarControls,
        Control[] filterControls,
        out DataGridView grid,
        out Label recordCountLabel,
        out Label statusLabel)
    {
        var shell = new ClassicPageShell(title, subtitle) { Dock = DockStyle.Fill };
        shell.ToolbarPanel.Controls.AddRange(toolbarControls);
        shell.FilterPanel.Controls.AddRange(filterControls);
        grid = shell.Grid;
        recordCountLabel = shell.RecordCountLabel;
        statusLabel = shell.ConnectionStatusLabel;
        return shell;
    }
}
