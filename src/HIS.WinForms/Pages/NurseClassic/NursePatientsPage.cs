using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Tra cứu người khám trong khoa cho vai trò Điều dưỡng / Lễ tân (Classic UI).
/// </summary>
public sealed class NursePatientsPage : UserControl
{
    private readonly INurseDashboardService? _service;
    private readonly IBillingService? _billingService;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private readonly ClassicPageShell _shell;
    private readonly TextBox _txtSearch;

    public NursePatientsPage(INurseDashboardService? service, IBillingService? billingService, int actorId)
    {
        _service = service;
        _billingService = billingService;
        _actorId = actorId;
        Dock = DockStyle.Fill;

        _shell = new ClassicPageShell("Người khám trong khoa", "Tra cứu hồ sơ bệnh nhân đã đăng ký hoặc từng khám tại khoa");

        DataGridViewHelper.SetColumnSpecs(
            _shell.Grid,
            new GridColumnSpec("PatientId", 75, 65, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("HoTen", 180, 140),
            new GridColumnSpec("NgaySinh", 100, 90),
            new GridColumnSpec("GioiTinh", 80, 70),
            new GridColumnSpec("SDT", 110, 95),
            new GridColumnSpec("CCCD", 120, 100),
            new GridColumnSpec("TongLuot", 85, 70, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("LanKhamGanNhat", 140, 120),
            new GridColumnSpec("TrangThaiGanNhat", 160, 130));
        _shell.Grid.SizeChanged += (_, _) => DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);

        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        var btnBillingHistory = ClassicPageShell.CreateClassicButton("Lịch sử viện phí", 150, ClassicButtonVariant.Default, AppIcons.Side_Billing);
        btnBillingHistory.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, ShowBillingHistoryAsync, _shell.ConnectionStatusLabel);

        _shell.ToolbarPanel.Controls.Add(btnRefresh);
        _shell.ToolbarPanel.Controls.Add(btnBillingHistory);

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

        _shell.Grid.DataSource = rows;
        SetHeader("PatientId", "Mã BN");
        SetHeader("HoTen", "Họ tên");
        SetHeader("NgaySinh", "Ngày sinh");
        SetHeader("GioiTinh", "Giới tính");
        SetHeader("SDT", "SĐT");
        SetHeader("CCCD", "CCCD");
        SetHeader("TongLuot", "Tổng lượt");
        SetHeader("LanKhamGanNhat", "Lần khám gần nhất");
        SetHeader("TrangThaiGanNhat", "Trạng thái gần nhất");

        DataGridViewHelper.ApplySmartColumnSizing(_shell.Grid);
        _shell.RecordCountLabel.Text = $"Tổng số: {rows.Count} bệnh nhân";
        _shell.ConnectionStatusLabel.Text = $"Đã tải {rows.Count} hồ sơ.";
    }

    private async Task ShowBillingHistoryAsync()
    {
        if (_billingService == null)
        {
            _shell.ConnectionStatusLabel.Text = "Chưa đăng ký IBillingService.";
            return;
        }

        if (!NursePageHelper.TryGetSelectedRowId(_shell.Grid, "PatientId", out int patientId))
        {
            MessageBox.Show(this, "Vui lòng chọn một bệnh nhân trong danh sách.", "Chưa chọn bệnh nhân",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string patientName = _shell.Grid.CurrentRow?.Cells["HoTen"]?.Value?.ToString() ?? $"#{patientId}";
        var history = await _billingService.GetPatientBillingHistoryAsync(patientId);
        if (IsDisposed || Disposing) return;

        using var dlg = new Form
        {
            Text = $"Lịch sử viện phí - {patientName}",
            Size = new Size(900, 480),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = ThemeColors.ContentBackground,
            Font = ClassicThemeHelper.BodyFont
        };

        var grid = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("SoHoaDon", 120, 100),
            new GridColumnSpec("NgayKham", 95, 85),
            new GridColumnSpec("MaLich", 105, 90),
            new GridColumnSpec("BacSi", 140, 110),
            new GridColumnSpec("TongChiPhi", 100, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("BHYTChiTra", 100, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("BNPhaiTra", 100, 85, DataGridViewContentAlignment.MiddleRight),
            new GridColumnSpec("TrangThai", 125, 100),
            new GridColumnSpec("PhuongThuc", 95, 80),
            new GridColumnSpec("NgayThu", 130, 110));

        grid.DataSource = history.Select(h => new
        {
            SoHoaDon = h.InvoiceNumber,
            NgayKham = h.ExamDate.ToString("dd/MM/yyyy"),
            MaLich = h.AppointmentCode,
            BacSi = h.DoctorName,
            TongChiPhi = h.TotalAmount.ToString("N0"),
            BHYTChiTra = h.InsuranceCoveredAmount.ToString("N0"),
            BNPhaiTra = h.PatientAmount.ToString("N0"),
            TrangThai = NursePageHelper.FormatInvoiceStatus(h.Status),
            PhuongThuc = h.PaymentMethod ?? "-",
            NgayThu = h.PaidAt?.ToString("dd/MM/yyyy HH:mm") ?? "-"
        }).ToList();
        DataGridViewHelper.ApplySmartColumnSizing(grid);

        dlg.Controls.Add(gridHost);
        dlg.ShowDialog(this);
    }

    private void SetHeader(string col, string header)
    {
        if (_shell.Grid.Columns.Contains(col))
            _shell.Grid.Columns[col]!.HeaderText = header;
    }
}
