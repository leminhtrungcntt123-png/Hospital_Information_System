using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages;

/// <summary>
/// Màn hình C: Sơ đồ giường bệnh (Read-Only dành cho Bác sĩ & Điều dưỡng).
/// Hiển thị 4 thẻ KPI công suất giường, bộ lọc khoa/trạng thái và bảng giường bệnh.
/// KHÔNG hiển thị đơn giá tiền giường và KHÔNG có nút Thêm/Xóa giường (thuộc quyền Admin).
/// </summary>
public sealed class InpatientBedMapPage : UserControl
{
    private readonly IInpatientService? _inpatientService;
    private readonly IDepartmentService? _departmentService;
    private readonly Action<int>? _onOpenAdmission;
    private readonly int _actorAccountId;
    private readonly bool _isHospitalWide;
    private int? _scopedDepartmentId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private Label _lblTotalBeds = null!;
    private Label _lblOccupiedBeds = null!;
    private Label _lblAvailableBeds = null!;
    private Label _lblOccupancyRate = null!;
    private ComboBox _cboDept = null!;
    private ComboBox _cboStatus = null!;
    private DataGridView _gridBeds = null!;
    private Button _btnOpenRecord = null!;
    private Label _lblCount = null!;
    private Label _lblStatus = null!;

    private List<InpatientBedDto> _beds = [];
    private bool _suppressReload;

    public InpatientBedMapPage(
        IInpatientService? inpatientService = null,
        IDepartmentService? departmentService = null,
        Action<int>? onOpenAdmission = null,
        int actorAccountId = 0)
    {
        _inpatientService = inpatientService;
        _departmentService = departmentService;
        _onOpenAdmission = onOpenAdmission;
        _actorAccountId = actorAccountId > 0 ? actorAccountId : (UserSession.Current?.AccountId ?? 0);
        _isHospitalWide = UserSession.Current is not null && UserSession.Current.IsAdmin;
        _scopedDepartmentId = UserSession.Current?.DepartmentId;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        BuildLayout();
        Load += async (_, _) => await InitializeAsync();
    }

    private void BuildLayout()
    {
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await LoadBedsAsync();

        _btnOpenRecord = ClassicPageShell.CreateClassicButton("Mở hồ sơ điều trị", 170, ClassicButtonVariant.Success, AppIcons.Act_View);
        _btnOpenRecord.Enabled = false;
        _btnOpenRecord.Click += (_, _) => OpenSelectedBedAdmission();

        _cboDept = new ComboBox { Width = 230, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont };
        _cboDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressReload) await LoadBedsAsync();
        };

        _cboStatus = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, Font = UiHelper.BodyFont };
        _cboStatus.Items.AddRange(["Tất cả trạng thái", "Giường trống", "Đang có bệnh nhân", "Đang bảo trì"]);
        _cboStatus.SelectedIndex = 0;
        _cboStatus.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressReload) await LoadBedsAsync();
        };

        var kpiPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        for (int i = 0; i < 4; i++) kpiPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        kpiPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        kpiPanel.Controls.Add(CreateKpiCard("Tổng giường hoạt động", AppIcons.Side_Rooms, ThemeColors.PrimaryBlue, out _lblTotalBeds), 0, 0);
        kpiPanel.Controls.Add(CreateKpiCard("Đang có bệnh nhân", AppIcons.Kpi_Patients, ThemeColors.Danger, out _lblOccupiedBeds), 1, 0);
        kpiPanel.Controls.Add(CreateKpiCard("Giường trống sẵn sàng", AppIcons.Status_Success, ThemeColors.Success, out _lblAvailableBeds), 2, 0);
        kpiPanel.Controls.Add(CreateKpiCard("Công suất sử dụng", AppIcons.Nav_Reports, ThemeColors.Warning, out _lblOccupancyRate), 3, 0);

        var shell = new ClassicPageShell(
            "Sơ đồ giường bệnh nội trú (Chỉ xem)",
            "Tra cứu công suất giường bệnh theo khoa — Quản lý danh mục & đơn giá giường thuộc quyền Admin.")
        {
            Dock = DockStyle.Fill
        };
        shell.SetSectionTitles("Thao tác", "Bộ lọc giường bệnh", "Danh sách giường bệnh nội trú");
        shell.ToolbarPanel.Controls.AddRange(new Control[] { btnRefresh, _btnOpenRecord });
        shell.SetInlineEditor("Tổng quan công suất giường bệnh (Chỉ xem)", kpiPanel);
        shell.FilterPanel.Controls.AddRange(new Control[]
        {
            ClassicPageShell.CreateFilterLabel("Khoa:"),
            _cboDept,
            ClassicPageShell.CreateFilterLabel("Trạng thái:"),
            _cboStatus,
            CreateLegendChip("● Trống", ThemeColors.Success, ThemeColors.SoftGreenSurface),
            CreateLegendChip("● Đang có bệnh nhân", ThemeColors.Danger, Color.FromArgb(254, 242, 242)),
            CreateLegendChip("● Đang bảo trì", ThemeColors.Warning, ThemeColors.SoftWarningSurface)
        });

        _gridBeds = shell.Grid;
        _gridBeds.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridBeds.SelectionChanged += (_, _) => UpdateOpenButtonState();
        _gridBeds.CellDoubleClick += (_, _) => OpenSelectedBedAdmission();
        _gridBeds.CellFormatting += FormatBedStatusCell;

        _lblCount = shell.RecordCountLabel;
        _lblStatus = shell.ConnectionStatusLabel;
        _lblStatus.Text = "Chế độ tra cứu lâm sàng — Quản lý danh mục & đơn giá giường thuộc quyền Admin.";

        Controls.Add(shell);
    }

    private async Task InitializeAsync()
    {
        if (_inpatientService is null) return;

        await _dbGate.WaitAsync();
        try
        {
            if (!_isHospitalWide && (!_scopedDepartmentId.HasValue || _scopedDepartmentId.Value <= 0))
            {
                var doc = await _inpatientService.ResolveDoctorByAccountAsync(_actorAccountId);
                var nurse = doc is null ? await _inpatientService.ResolveNurseByAccountAsync(_actorAccountId) : null;
                _scopedDepartmentId = doc?.DepartmentId ?? nurse?.DepartmentId;
            }

            _suppressReload = true;
            _cboDept.Items.Clear();
            var depts = _departmentService != null
                ? (await _departmentService.GetDepartmentsAsync()).ToList()
                : new List<DepartmentListItemDto>();

            if (_isHospitalWide)
            {
                _cboDept.Items.Add(new DeptItem(null, "Tất cả khoa"));
                foreach (var d in depts) _cboDept.Items.Add(new DeptItem(d.Id, d.Name));
                _cboDept.Enabled = true;
            }
            else if (_scopedDepartmentId.HasValue && _scopedDepartmentId.Value > 0)
            {
                var own = depts.FirstOrDefault(d => d.Id == _scopedDepartmentId.Value);
                var name = own?.Name ?? UserSession.Current?.DepartmentName ?? $"Khoa #{_scopedDepartmentId.Value}";
                _cboDept.Items.Add(new DeptItem(_scopedDepartmentId.Value, name));
                _cboDept.Enabled = false;
            }
            else
            {
                _cboDept.Items.Add(new DeptItem(-1, "Không có phạm vi khoa hợp lệ"));
                _cboDept.Enabled = false;
            }

            if (_cboDept.Items.Count > 0) _cboDept.SelectedIndex = 0;
            _suppressReload = false;
        }
        finally
        {
            _dbGate.Release();
        }

        await LoadBedsAsync();
    }

    private async Task LoadBedsAsync()
    {
        if (_inpatientService is null) return;

        await _dbGate.WaitAsync();
        try
        {
            var deptId = _isHospitalWide
                ? (_cboDept.SelectedItem as DeptItem)?.Id
                : _scopedDepartmentId;
            BedStatus? status = _cboStatus.SelectedIndex switch
            {
                1 => BedStatus.Available,
                2 => BedStatus.Occupied,
                3 => BedStatus.Maintenance,
                _ => null
            };

            var summary = await _inpatientService.GetBedOccupancySummaryAsync(_actorAccountId, deptId);
            _lblTotalBeds.Text = summary.TotalActiveBeds.ToString();
            _lblOccupiedBeds.Text = summary.OccupiedBeds.ToString();
            _lblAvailableBeds.Text = summary.AvailableBeds.ToString();
            _lblOccupancyRate.Text = $"{summary.OccupancyRatePercent:0.0}%";

            var beds = await _inpatientService.GetBedsAsync(_actorAccountId, deptId, status);
            _beds = beds.ToList();

            _gridBeds.DataSource = _beds.Select(b => new
            {
                b.Id,
                b.CurrentAdmissionId,
                Khoa = b.DepartmentName,
                Phong = b.RoomNumber,
                MaGiuong = b.BedCode,
                TrangThai = b.Status switch
                {
                    BedStatus.Available => "Trống",
                    BedStatus.Occupied => "Đang có bệnh nhân",
                    _ => "Bảo trì"
                },
                BenhNhanDangNam = string.IsNullOrWhiteSpace(b.CurrentPatientName) ? "—" : b.CurrentPatientName
            }).ToList();

            DataGridViewHelper.ApplyFixedColumns(_gridBeds,
                ("Id", "Id", 0, DataGridViewContentAlignment.MiddleLeft),
                ("CurrentAdmissionId", "AdmId", 0, DataGridViewContentAlignment.MiddleLeft),
                ("Khoa", "Khoa điều trị", 185, DataGridViewContentAlignment.MiddleLeft),
                ("Phong", "Phòng", 100, DataGridViewContentAlignment.MiddleCenter),
                ("MaGiuong", "Mã giường", 130, DataGridViewContentAlignment.MiddleCenter),
                ("TrangThai", "Trạng thái giường", 190, DataGridViewContentAlignment.MiddleCenter),
                ("BenhNhanDangNam", "Bệnh nhân đang nằm", 250, DataGridViewContentAlignment.MiddleLeft));

            if (_gridBeds.Columns["Id"] is { } idCol) idCol.Visible = false;
            if (_gridBeds.Columns["CurrentAdmissionId"] is { } admCol) admCol.Visible = false;

            _lblCount.Text = $"Tổng số: {_beds.Count} giường";
            UpdateOpenButtonState();
        }
        finally
        {
            _dbGate.Release();
        }
    }

    private void UpdateOpenButtonState()
    {
        var admId = _gridBeds.CurrentRow?.Cells["CurrentAdmissionId"]?.Value as int?;
        _btnOpenRecord.Enabled = admId.HasValue && admId.Value > 0;
    }

    private void OpenSelectedBedAdmission()
    {
        if (_gridBeds.CurrentRow?.Cells["CurrentAdmissionId"]?.Value is int admId && admId > 0)
        {
            if (_onOpenAdmission != null)
            {
                _onOpenAdmission.Invoke(admId);
                return;
            }

            if (FindForm() is MainForm mainForm)
            {
                mainForm.OpenInpatientTreatmentForAdmission(admId);
            }
        }
    }

    private static Panel CreateKpiCard(string title, Image? icon, Color accent, out Label valueLabel)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 76,
            BackColor = ThemeColors.PanelBackground,
            Margin = new Padding(4),
            Padding = new Padding(12, 8, 12, 8)
        };
        ClassicThemeHelper.AttachPanelBorder(card, accent, 2);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var pic = new PictureBox
        {
            Image = icon != null ? UiHelper.ResizeIcon(icon, 36) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        };
        layout.Controls.Add(pic, 0, 0);
        layout.SetRowSpan(pic, 2);

        var lblTitle = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.MutedText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.BottomLeft,
            UseMnemonic = false
        };
        valueLabel = new Label
        {
            Text = "0",
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            UseMnemonic = false
        };

        layout.Controls.Add(lblTitle, 1, 0);
        layout.Controls.Add(valueLabel, 1, 1);
        card.Controls.Add(layout);
        return card;
    }

    private void FormatBedStatusCell(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (_gridBeds.Columns[e.ColumnIndex].Name != "TrangThai" || e.Value is not string text || e.CellStyle is null) return;

        if (text.Contains("Trống", StringComparison.OrdinalIgnoreCase))
        {
            e.CellStyle.ForeColor = ThemeColors.Success;
            e.CellStyle.BackColor = ThemeColors.SoftGreenSurface;
            e.CellStyle.Font = UiHelper.BodyBoldFont;
        }
        else if (text.Contains("bệnh nhân", StringComparison.OrdinalIgnoreCase))
        {
            e.CellStyle.ForeColor = ThemeColors.Danger;
            e.CellStyle.BackColor = Color.FromArgb(254, 242, 242);
            e.CellStyle.Font = UiHelper.BodyBoldFont;
        }
        else if (text.Contains("Bảo trì", StringComparison.OrdinalIgnoreCase))
        {
            e.CellStyle.ForeColor = ThemeColors.Warning;
            e.CellStyle.BackColor = ThemeColors.SoftWarningSurface;
            e.CellStyle.Font = UiHelper.BodyBoldFont;
        }
    }

    private static Label CreateLegendChip(string text, Color foreColor, Color backColor) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = foreColor,
        BackColor = backColor,
        Font = new Font("Segoe UI", 8.8F, FontStyle.Bold),
        Padding = new Padding(8, 4, 8, 4),
        Margin = new Padding(4, 3, 2, 3),
        BorderStyle = BorderStyle.FixedSingle,
        UseMnemonic = false
    };

    private sealed record DeptItem(int? Id, string Text)
    {
        public override string ToString() => Text;
    }
}
