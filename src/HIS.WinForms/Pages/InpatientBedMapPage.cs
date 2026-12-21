using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;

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
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private Label _lblTotalBeds = null!;
    private Label _lblOccupiedBeds = null!;
    private Label _lblAvailableBeds = null!;
    private Label _lblOccupancyRate = null!;
    private ComboBox _cboDept = null!;
    private ComboBox _cboStatus = null!;
    private DataGridView _gridBeds = null!;
    private Button _btnOpenRecord = null!;
    private Label _lblStatus = null!;

    private List<InpatientBedDto> _beds = [];
    private bool _suppressReload;

    public InpatientBedMapPage(
        IInpatientService? inpatientService = null,
        IDepartmentService? departmentService = null,
        Action<int>? onOpenAdmission = null)
    {
        _inpatientService = inpatientService;
        _departmentService = departmentService;
        _onOpenAdmission = onOpenAdmission;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;

        BuildLayout();
        Load += async (_, _) => await InitializeAsync();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10),
            BackColor = ThemeColors.ContentBackground
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 98));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // 1. Header
        var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 8, 12, 8) };
        header.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, header.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        var lblTitle = new Label
        {
            Text = "Sơ đồ giường bệnh nội trú (Chỉ xem)",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            AutoSize = true,
            Location = new Point(12, 10)
        };
        _lblStatus = new Label
        {
            Text = "Chế độ tra cứu lâm sàng — Quản lý danh mục & đơn giá giường thuộc quyền Quản trị viên (Admin).",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            ForeColor = ThemeColors.MutedText,
            AutoSize = true,
            UseMnemonic = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        header.Resize += (_, _) => _lblStatus.Location = new Point(header.ClientSize.Width - _lblStatus.Width - 14, 15);
        header.Controls.AddRange([lblTitle, _lblStatus]);
        root.Controls.Add(header, 0, 0);

        // 2. 4 KPI Cards
        var kpiPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 8)
        };
        for (int i = 0; i < 4; i++) kpiPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

        kpiPanel.Controls.Add(CreateKpiCard("TỔNG GIƯỜNG HOẠT ĐỘNG", ThemeColors.PrimaryBlue, out _lblTotalBeds), 0, 0);
        kpiPanel.Controls.Add(CreateKpiCard("ĐANG CÓ BỆNH NHÂN", ThemeColors.Danger, out _lblOccupiedBeds), 1, 0);
        kpiPanel.Controls.Add(CreateKpiCard("GIƯỜNG TRỐNG SẴN SÀNG", ThemeColors.Success, out _lblAvailableBeds), 2, 0);
        kpiPanel.Controls.Add(CreateKpiCard("CÔNG SUẤT SỬ DỤNG", ThemeColors.Warning, out _lblOccupancyRate), 3, 0);
        root.Controls.Add(kpiPanel, 0, 1);

        // 3. Filter & Action Bar
        var filterBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(10, 9, 10, 8),
            WrapContents = false
        };
        filterBar.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, filterBar.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        _cboDept = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 3, 8, 0) };
        _cboDept.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressReload) await LoadBedsAsync();
        };

        _cboStatus = new ComboBox { Width = 195, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 3, 10, 0) };
        _cboStatus.Items.AddRange(["Tất cả trạng thái", "Giường trống", "Đang có bệnh nhân", "Đang bảo trì"]);
        _cboStatus.SelectedIndex = 0;
        _cboStatus.SelectedIndexChanged += async (_, _) =>
        {
            if (!_suppressReload) await LoadBedsAsync();
        };

        var btnRefresh = new Button
        {
            Text = "Làm mới",
            Width = 100,
            Height = 32,
            Margin = new Padding(0, 1, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = ThemeColors.DarkBlue,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnRefresh.FlatAppearance.BorderColor = ThemeColors.GridBorder;
        btnRefresh.Click += async (_, _) => await LoadBedsAsync();

        _btnOpenRecord = new Button
        {
            Text = "Mở hồ sơ điều trị →",
            Width = 185,
            Height = 32,
            Margin = new Padding(0, 1, 0, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = ThemeColors.PrimaryBlue,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Enabled = false
        };
        _btnOpenRecord.FlatAppearance.BorderColor = ThemeColors.PrimaryBlue;
        _btnOpenRecord.Click += (_, _) => OpenSelectedBedAdmission();

        filterBar.Controls.AddRange(
        [
            new Label { Text = "Khoa:", AutoSize = true, Padding = new Padding(0, 6, 4, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) },
            _cboDept,
            new Label { Text = "Trạng thái:", AutoSize = true, Padding = new Padding(12, 6, 4, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) },
            _cboStatus,
            btnRefresh,
            _btnOpenRecord
        ]);
        root.Controls.Add(filterBar, 0, 2);

        // 4. Bed Grid (NO DailyRate column!)
        var gridCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(8), Margin = new Padding(0, 8, 0, 0) };
        gridCard.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, gridCard.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);

        _gridBeds = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(_gridBeds);
        _gridBeds.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridBeds.SelectionChanged += (_, _) => UpdateOpenButtonState();
        _gridBeds.CellDoubleClick += (_, _) => OpenSelectedBedAdmission();

        gridCard.Controls.Add(_gridBeds);
        root.Controls.Add(gridCard, 0, 3);

        Controls.Add(root);
    }

    private async Task InitializeAsync()
    {
        if (_inpatientService is null) return;

        await _dbGate.WaitAsync();
        try
        {
            _suppressReload = true;
            _cboDept.Items.Clear();
            _cboDept.Items.Add(new DeptItem(null, "Tất cả khoa"));
            if (_departmentService != null)
            {
                var depts = await _departmentService.GetDepartmentsAsync();
                foreach (var d in depts) _cboDept.Items.Add(new DeptItem(d.Id, d.Name));
            }
            _cboDept.SelectedIndex = 0;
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
            var deptId = (_cboDept.SelectedItem as DeptItem)?.Id;
            BedStatus? status = _cboStatus.SelectedIndex switch
            {
                1 => BedStatus.Available,
                2 => BedStatus.Occupied,
                3 => BedStatus.Maintenance,
                _ => null
            };

            var summary = await _inpatientService.GetBedOccupancySummaryAsync(deptId);
            _lblTotalBeds.Text = summary.TotalActiveBeds.ToString();
            _lblOccupiedBeds.Text = summary.OccupiedBeds.ToString();
            _lblAvailableBeds.Text = summary.AvailableBeds.ToString();
            _lblOccupancyRate.Text = $"{summary.OccupancyRatePercent:0.0}%";

            var beds = await _inpatientService.GetBedsAsync(deptId, status);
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
                ("Khoa", "Khoa điều trị", 180, DataGridViewContentAlignment.MiddleLeft),
                ("Phong", "Phòng", 100, DataGridViewContentAlignment.MiddleCenter),
                ("MaGiuong", "Mã giường", 110, DataGridViewContentAlignment.MiddleCenter),
                ("TrangThai", "Trạng thái giường", 150, DataGridViewContentAlignment.MiddleCenter),
                ("BenhNhanDangNam", "Bệnh nhân đang nằm", 240, DataGridViewContentAlignment.MiddleLeft));

            if (_gridBeds.Columns["Id"] is { } idCol) idCol.Visible = false;
            if (_gridBeds.Columns["CurrentAdmissionId"] is { } admCol) admCol.Visible = false;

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

    private static Panel CreateKpiCard(string title, Color accent, out Label valueLabel)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 8, 0),
            Padding = new Padding(12, 8, 12, 8)
        };
        card.Paint += (_, e) =>
        {
            ControlPaint.DrawBorder(e.Graphics, card.ClientRectangle, ThemeColors.Border, ButtonBorderStyle.Solid);
            using var brush = new SolidBrush(accent);
            e.Graphics.FillRectangle(brush, 0, 0, 5, card.Height);
        };

        var lblTitle = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = ThemeColors.MutedText,
            Dock = DockStyle.Top,
            Height = 20
        };
        valueLabel = new Label
        {
            Text = "0",
            Font = new Font("Segoe UI", 16f, FontStyle.Bold),
            ForeColor = accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        card.Controls.Add(valueLabel);
        card.Controls.Add(lblTitle);
        return card;
    }

    private sealed record DeptItem(int? Id, string Text)
    {
        public override string ToString() => Text;
    }
}
