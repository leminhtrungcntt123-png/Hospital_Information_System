using System.Reflection;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Tra cứu người khám trong khoa cho vai trò Điều dưỡng / Lễ tân (Classic UI).
/// Tách bạch lâm sàng và tài chính: không mở lịch sử viện phí/thu ngân trên màn điều dưỡng.
/// </summary>
public sealed class NursePatientsPage : UserControl
{
    private readonly INurseDashboardService? _service;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private readonly ClassicPageShell _shell;
    private readonly TextBox _txtSearch;

    public NursePatientsPage(INurseDashboardService? service, IBillingService? billingService, int actorId)
    {
        _service = service;
        _ = billingService;
        _actorId = actorId;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell("Người khám trong khoa", "Tra cứu hồ sơ bệnh nhân đã đăng ký hoặc từng khám tại khoa");
        EnableGridDoubleBuffering(_shell.Grid);

        DataGridViewHelper.SetColumnSpecs(
            _shell.Grid,
            new GridColumnSpec("PatientId", 55, 68, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("HoTen", 190, 155),
            new GridColumnSpec("NgaySinh", 95, 92, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("GioiTinh", 70, 76, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("SDT", 105, 102, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("CCCD", 115, 112, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("TongLuot", 75, 86, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("LanKhamGanNhat", 135, 132, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("TrangThaiGanNhat", 145, 128));
        _shell.Grid.SizeChanged += (_, _) =>
        {
            DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);
            _shell.Grid.Invalidate();
        };

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        _shell.ToolbarPanel.Controls.Add(btnRefresh);

        _txtSearch = NursePageHelper.CreateSearchTextBox("Họ tên, số điện thoại, CCCD...", 320);
        _txtSearch.Margin = new Padding(0, 4, 4, 4);
        _txtSearch.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
            }
        };

        var btnSearch = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Search, "Tìm kiếm");
        btnSearch.Margin = new Padding(0, 4, 4, 4);
        btnSearch.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        var btnClear = NursePageHelper.CreateIconFilterButton(AppIcons.Act_Close, "Xóa lọc", ClassicButtonVariant.Default, width: 44, height: 36, iconSize: 24);
        btnClear.Click += async (_, _) =>
        {
            _txtSearch.Clear();
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
        };

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(btnSearch);
        _shell.FilterPanel.Controls.Add(btnClear);

        Controls.Add(_shell);
        Load += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
    }

    private async Task LoadDataAsync()
    {
        if (_service == null || _actorId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "Thiếu dịch vụ hoặc phiên đăng nhập điều dưỡng.";
            return;
        }

        _shell.ConnectionStatusLabel.Text = "Đang tải danh sách bệnh nhân...";
        var res = await _service.GetPatientsAsync(_actorId, _txtSearch.Text, page: 1, pageSize: 100);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess || res.Value == null)
        {
            _shell.Grid.DataSource = null;
            _shell.RecordCountLabel.Text = "Tổng số: 0";
            _shell.ConnectionStatusLabel.Text = res.Error.Message;
            return;
        }

        var rows = res.Value.Select(p => new
        {
            p.PatientId,
            HoTen = p.FullName,
            NgaySinh = p.DateOfBirth.ToString("dd/MM/yyyy"),
            GioiTinh = p.Gender,
            SDT = p.PhoneNumber,
            CCCD = p.NationalId ?? "-",
            TongLuot = p.TotalVisits,
            LanKhamGanNhat = p.LastVisitDate?.ToString("dd/MM/yyyy HH:mm") ?? "-",
            TrangThaiGanNhat = p.LastVisitStatusId.HasValue
                ? NursePageHelper.FormatAppointmentStatus(p.LastVisitStatusId.Value)
                : "-"
        }).ToList();

        _shell.Grid.SuspendLayout();
        try
        {
            _shell.Grid.DataSource = null;
            _shell.Grid.DataSource = rows;
            SetHeader("PatientId", "Mã BN");
            SetHeader("HoTen", "Họ tên");
            SetHeader("NgaySinh", "Ngày sinh");
            SetHeader("GioiTinh", "Giới tính");
            SetHeader("SDT", "SĐT");
            SetHeader("CCCD", "CCCD");
            SetHeader("TongLuot", "Lượt khám");
            SetHeader("LanKhamGanNhat", "Khám gần nhất");
            SetHeader("TrangThaiGanNhat", "Trạng thái");

            DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);
        }
        finally
        {
            _shell.Grid.ResumeLayout(true);
            _shell.Grid.PerformLayout();
            _shell.Grid.Invalidate();
        }
        _shell.RecordCountLabel.Text = $"Tổng số: {rows.Count} bệnh nhân";
        _shell.ConnectionStatusLabel.Text = $"Đã tải {rows.Count} hồ sơ.";
    }

    private static void EnableGridDoubleBuffering(DataGridView grid)
    {
        typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(grid, true, null);
    }

    private void SetHeader(string col, string header)
    {
        if (_shell.Grid.Columns.Contains(col))
            _shell.Grid.Columns[col]!.HeaderText = header;
    }
}
