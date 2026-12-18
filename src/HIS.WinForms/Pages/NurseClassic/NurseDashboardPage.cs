using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Bàn làm việc tổng quan cho Điều dưỡng / Lễ tân (Classic UI).
/// </summary>
public sealed class NurseDashboardPage : UserControl
{
    private readonly INurseDashboardService? _service;
    private readonly int _actorId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private Label _lblDeptHeader = null!;
    private Label _lblTotalVal = null!;
    private Label _lblWaitVitalsVal = null!;
    private Label _lblReadyVal = null!;
    private Label _lblProgressDoneVal = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;
    private TextBox _txtSearch = null!;
    private ComboBox _cboStatusFilter = null!;
    private DataGridView _dgvTasks = null!;

    private NurseDashboardSummaryDto? _summary;

    public NurseDashboardPage(INurseDashboardService? service, int actorId)
    {
        _service = service;
        _actorId = actorId;
        BuildLayout();
        Load += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(8);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.ContentBackground
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 0. Compact Toolbar
        var (toolbar, toolbarSection) = NursePageHelper.CreateCompactToolbar(root);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _lblStatus);
        _lblDeptHeader = new Label
        {
            AutoSize = true,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Text = "Khoa: Đang tải..."
        };
        toolbar.Controls.Add(btnRefresh);
        toolbar.Controls.Add(_lblDeptHeader);

        // 1. 4 KPI Cards (matching DepartmentHeadDashboardPage)
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        cards.Controls.Add(NursePageHelper.CreateStatCard("Tổng lượt hôm nay", AppIcons.Kpi_Appointments, ThemeColors.PrimaryBlue, out _lblTotalVal), 0, 0);
        cards.Controls.Add(NursePageHelper.CreateStatCard("Chờ đo sinh hiệu", AppIcons.Status_Warning, ThemeColors.Warning, out _lblWaitVitalsVal), 1, 0);
        cards.Controls.Add(NursePageHelper.CreateStatCard("Sẵn sàng khám", AppIcons.Status_Success, ThemeColors.Success, out _lblReadyVal), 2, 0);
        cards.Controls.Add(NursePageHelper.CreateStatCard("Đang khám / Hoàn tất", AppIcons.Kpi_Patients, ThemeColors.ChartPurple, out _lblProgressDoneVal), 3, 0);

        // 2. Tasks Section
        var bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground };

        _txtSearch = NursePageHelper.CreateSearchTextBox("Tìm mã hẹn, bệnh nhân, bác sĩ, phòng...", 320);
        _txtSearch.TextChanged += (_, _) => BindGrid();

        _cboStatusFilter = NursePageHelper.CreateFilterComboBox(240);
        _cboStatusFilter.Items.AddRange(new object[]
        {
            "Tất cả trạng thái",
            "Chờ đo sinh hiệu",
            "Đã xác nhận (Chờ check-in)",
            "Sẵn sàng khám",
            "Đang khám"
        });
        _cboStatusFilter.SelectedIndex = 0;
        _cboStatusFilter.SelectedIndexChanged += (_, _) => BindGrid();

        var filterBar = NursePageHelper.CreateFilterBar();
        filterBar.Margin = new Padding(0);
        filterBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            int y = filterBar.ClientSize.Height - 1;
            if (y >= 0) e.Graphics.DrawLine(pen, 0, y, filterBar.ClientSize.Width, y);
        };
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm kiếm:"));
        filterBar.Controls.Add(_txtSearch);
        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        filterBar.Controls.Add(_cboStatusFilter);

        _dgvTasks = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("MaLich", 105, 90),
            new GridColumnSpec("STT", 65, 55, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("BenhNhan", 165, 130),
            new GridColumnSpec("NgaySinh", 95, 85),
            new GridColumnSpec("GioiTinh", 75, 65),
            new GridColumnSpec("SDT", 105, 95),
            new GridColumnSpec("BacSi", 145, 115),
            new GridColumnSpec("Phong", 80, 65),
            new GridColumnSpec("GioHen", 75, 65, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("TrangThai", 160, 130),
            new GridColumnSpec("SinhHieu", 90, 75));

        bodyPanel.Controls.Add(gridHost);
        bodyPanel.Controls.Add(filterBar);
        gridHost.BringToFront();

        var queueSection = NursePageHelper.CreateStandaloneSection("Tác vụ & Hàng đợi hôm nay của điều dưỡng", bodyPanel);

        // 3. Footer
        var footer = NursePageHelper.CreateFooter(out _lblRecordCount, out _lblStatus);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(cards, 0, 1);
        root.Controls.Add(queueSection, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private async Task LoadDataAsync()
    {
        if (_service == null || _actorId <= 0)
        {
            _lblStatus.Text = "Thiếu dịch vụ hoặc phiên đăng nhập điều dưỡng.";
            return;
        }

        _lblStatus.Text = "Đang tải tổng quan điều dưỡng...";
        var res = await _service.GetDashboardSummaryAsync(_actorId);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess || res.Value == null)
        {
            _summary = null;
            _dgvTasks.DataSource = null;
            _lblDeptHeader.Text = "Khoa: Chưa phân công";
            _lblStatus.Text = res.Error.Message;
            return;
        }

        _summary = res.Value;
        _lblDeptHeader.Text = $"Khoa: {_summary.DepartmentName} · Ngày {_summary.Date:dd/MM/yyyy}";
        _lblTotalVal.Text = _summary.TotalToday.ToString();
        _lblWaitVitalsVal.Text = _summary.WaitingVitalsCount.ToString();
        _lblReadyVal.Text = _summary.ReadyForDoctorCount.ToString();
        _lblProgressDoneVal.Text = $"{_summary.InProgressCount} / {_summary.CompletedCount}";

        BindGrid();
        _lblStatus.Text = $"Cập nhật lúc {DateTime.Now:HH:mm:ss}";
    }

    private void BindGrid()
    {
        if (_summary == null || IsDisposed || Disposing) return;

        IEnumerable<VitalSignsQueueItemDto> items = _summary.TodayTasks;

        int filterIdx = _cboStatusFilter.SelectedIndex;
        items = filterIdx switch
        {
            1 => items.Where(x => x.StatusId == (int)AppointmentStatusId.CheckedIn),
            2 => items.Where(x => x.StatusId == (int)AppointmentStatusId.Confirmed),
            3 => items.Where(x => x.StatusId == (int)AppointmentStatusId.ReadyForDoctor),
            4 => items.Where(x => x.StatusId == (int)AppointmentStatusId.InProgress),
            _ => items
        };

        string kw = _txtSearch.Text.Trim();
        if (!string.IsNullOrEmpty(kw))
        {
            items = items.Where(x =>
                x.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || x.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || x.PhoneNumber.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || (x.DoctorName?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)
                || (x.RoomName?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var rows = items.Select(x => new
        {
            x.AppointmentId,
            MaLich = x.AppointmentCode,
            STT = x.QueueNumber ?? "-",
            BenhNhan = x.PatientName,
            NgaySinh = x.BirthDate.ToString("dd/MM/yyyy"),
            GioiTinh = x.Gender,
            SDT = x.PhoneNumber,
            BacSi = x.DoctorName ?? "Chưa phân công",
            Phong = string.IsNullOrWhiteSpace(x.RoomName) ? "-" : x.RoomName,
            GioHen = x.ScheduledTime.ToString("HH:mm"),
            TrangThai = NursePageHelper.FormatAppointmentStatus(x.StatusId),
            SinhHieu = x.HasVitalSigns ? "Đã đo" : "Chưa đo"
        }).ToList();

        _dgvTasks.DataSource = rows;
        if (_dgvTasks.Columns.Contains("AppointmentId"))
            _dgvTasks.Columns["AppointmentId"]!.Visible = false;

        SetHeader("MaLich", "Mã lịch");
        SetHeader("STT", "STT");
        SetHeader("BenhNhan", "Bệnh nhân");
        SetHeader("NgaySinh", "Ngày sinh");
        SetHeader("GioiTinh", "Giới tính");
        SetHeader("SDT", "SĐT");
        SetHeader("BacSi", "Bác sĩ");
        SetHeader("Phong", "Phòng");
        SetHeader("GioHen", "Giờ hẹn");
        SetHeader("TrangThai", "Trạng thái");
        SetHeader("SinhHieu", "Sinh hiệu");

        DataGridViewHelper.ApplySmartColumnSizing(_dgvTasks);
        _lblRecordCount.Text = $"Tổng số: {rows.Count} lượt";
    }

    private void SetHeader(string col, string header)
    {
        if (_dgvTasks.Columns.Contains(col))
            _dgvTasks.Columns[col]!.HeaderText = header;
    }
}
