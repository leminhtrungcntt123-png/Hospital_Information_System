using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

internal static class DepartmentHeadPageHelper
{
    public static bool TryGetSelectedRowId(DataGridView grid, string columnName, out int id)
    {
        id = 0;
        if (!grid.Columns.Contains(columnName)) return false;
        var row = grid.CurrentRow ?? (grid.SelectedRows.Count > 0 ? grid.SelectedRows[0] : null);
        if (row == null) return false;
        object? val = row.Cells[columnName].Value;
        return val is int i && (id = i) > 0;
    }

    public static async Task<int> ResolveDepartmentIdAsync(IDepartmentHeadService service, int actorId)
        => actorId > 0 ? await service.ResolveDepartmentIdByAccountIdAsync(actorId) : 0;

    /// <summary>
    /// Serializes async DB operations per page (one scoped DbContext per page) and swallows disposal races on tab switch.
    /// </summary>
    public static async Task RunExclusiveAsync(
        Control owner,
        SemaphoreSlim gate,
        Func<Task> action,
        Label? statusLabel = null)
    {
        if (owner.IsDisposed || owner.Disposing) return;
        await gate.WaitAsync();
        try
        {
            if (owner.IsDisposed || owner.Disposing) return;
            await action();
        }
        catch (ObjectDisposedException)
        {
            // Ignore continuations completing after the user switched away or closed the form.
        }
        catch (Exception ex)
        {
            if (!owner.IsDisposed && !owner.Disposing && statusLabel != null)
                statusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            gate.Release();
        }
    }

    public static string FormatShift(ExamShift shift) => shift switch
    {
        ExamShift.Morning => "Ca sáng",
        ExamShift.Afternoon => "Ca chiều",
        _ => shift.ToString()
    };

    public static string FormatScheduleStatus(DoctorScheduleStatus status) => status switch
    {
        DoctorScheduleStatus.Bidding => "Chờ duyệt",
        DoctorScheduleStatus.Approved => "Đã duyệt",
        DoctorScheduleStatus.Rejected => "Từ chối",
        DoctorScheduleStatus.Reallocated => "Đã điều chuyển",
        DoctorScheduleStatus.Cancelled => "Đã hủy",
        _ => status.ToString()
    };

    public static string FormatExceptionType(ScheduleExceptionType type) => type switch
    {
        ScheduleExceptionType.Leave => "Nghỉ phép",
        ScheduleExceptionType.Training => "Đào tạo / Tập huấn",
        ScheduleExceptionType.Surgery => "Phẫu thuật",
        ScheduleExceptionType.ShiftSwap => "Đổi ca",
        _ => type.ToString()
    };

    public static string FormatExceptionStatus(ScheduleExceptionStatus status) => status switch
    {
        ScheduleExceptionStatus.Pending => "Chờ duyệt",
        ScheduleExceptionStatus.Approved => "Đã duyệt",
        ScheduleExceptionStatus.Rejected => "Từ chối",
        _ => status.ToString()
    };

    public static string FormatPeriodStatus(SchedulingPeriodStatus status) => status switch
    {
        SchedulingPeriodStatus.Draft => "Nháp",
        SchedulingPeriodStatus.Open => "Đang mở đăng ký",
        SchedulingPeriodStatus.Reviewing => "Đang xét duyệt",
        SchedulingPeriodStatus.Published => "Đã công bố",
        SchedulingPeriodStatus.Closed => "Đã đóng",
        _ => status.ToString()
    };

    public static string FormatDemandLevel(DemandLevel level) => level switch
    {
        DemandLevel.Empty => "Trống",
        DemandLevel.Available => "Đủ / Còn chỗ",
        DemandLevel.HighCompetition => "Cạnh tranh cao",
        _ => level.ToString()
    };
}
