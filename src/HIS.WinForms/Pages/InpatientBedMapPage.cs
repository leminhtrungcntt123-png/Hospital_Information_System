using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Common;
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
    private Button _btnTransferBed = null!;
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

        _btnTransferBed = ClassicPageShell.CreateClassicButton("Chuyển giường", 145, ClassicButtonVariant.Warning, AppIcons.Act_Edit);
        _btnTransferBed.Enabled = false;
        _btnTransferBed.Click += async (_, _) =>
        {
            _btnTransferBed.Enabled = false;
            try { await OpenTransferBedDialogAsync(); }
            finally { if (!IsDisposed && !Disposing) UpdateOpenButtonState(); }
        };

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
        shell.ToolbarPanel.Controls.AddRange(new Control[] { btnRefresh, _btnOpenRecord, _btnTransferBed });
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
        _gridBeds.CurrentCellChanged += (_, _) => UpdateOpenButtonState();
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
            if (IsDisposed || Disposing) return;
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
            if (IsDisposed || Disposing) return;
            _lblTotalBeds.Text = summary.TotalActiveBeds.ToString();
            _lblOccupiedBeds.Text = summary.OccupiedBeds.ToString();
            _lblAvailableBeds.Text = summary.AvailableBeds.ToString();
            _lblOccupancyRate.Text = $"{summary.OccupancyRatePercent:0.0}%";

            var beds = await _inpatientService.GetBedsAsync(_actorAccountId, deptId, status);
            if (IsDisposed || Disposing) return;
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
        bool hasActive = admId.HasValue && admId.Value > 0;
        _btnOpenRecord.Enabled = hasActive;
        _btnTransferBed.Enabled = hasActive;
    }

    private async Task OpenTransferBedDialogAsync()
    {
        if (_inpatientService is null) return;
        if (_gridBeds.CurrentRow?.Cells["CurrentAdmissionId"]?.Value is not int admId || admId <= 0) return;

        var currentBed = _beds.FirstOrDefault(b => b.CurrentAdmissionId == admId);
        if (currentBed is null) return;

        IReadOnlyList<InpatientBedDto> availableBeds;
        await _dbGate.WaitAsync();
        try
        {
            if (IsDisposed || Disposing) return;
            var allBeds = await _inpatientService.GetTransferTargetsAsync(_actorAccountId, admId);
            availableBeds = allBeds.Where(b => b.Id != currentBed.Id && b.IsActive && b.Status == BedStatus.Available).ToList();
        }
        finally
        {
            _dbGate.Release();
        }

        if (IsDisposed || Disposing) return;
        if (availableBeds.Count == 0)
        {
            MessageBox.Show(this, "Hiện không còn giường trống nào để chuyển.", "Hết giường trống", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Chuyển giường nội trú — {currentBed.CurrentPatientName}",
            Width = 660,
            Height = 390,
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Color.White,
            Font = ClassicThemeHelper.BodyFont
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var lblCurrent = new Label
        {
            Text = $"Bệnh nhân: {currentBed.CurrentPatientName}  |  Giường hiện tại: {currentBed.RoomNumber}/{currentBed.BedCode} ({currentBed.DepartmentName}) — {currentBed.DailyRate:N0} đ/ngày",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Dock = DockStyle.Fill,
            AutoSize = true
        };
        layout.Controls.Add(lblCurrent, 0, 0);
        layout.SetColumnSpan(lblCurrent, 2);

        var cboTarget = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var b in availableBeds)
            cboTarget.Items.Add(new BedTransferOption(b.Id, $"{b.DepartmentName} — {b.RoomNumber}/{b.BedCode} — {b.DailyRate:N0} đ/ngày"));
        cboTarget.SelectedIndex = 0;

        var txtReason = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            Height = 76,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "VD: Chuyển phòng chức năng / hồi sức tích cực theo dõi sát..."
        };

        var lblNote = new Label
        {
            Text = "Hệ thống lưu giờ chuyển và đơn giá từng giường. Tiền giường được tính lại theo từng ngày khi ra viện.",
            ForeColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
            Dock = DockStyle.Fill,
            AutoSize = true
        };

        layout.Controls.Add(new Label { Text = "Giường đích:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = ClassicThemeHelper.BodyBoldFont }, 0, 1);
        layout.Controls.Add(cboTarget, 1, 1);
        layout.Controls.Add(new Label { Text = "Lý do chuyển:", Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, Font = ClassicThemeHelper.BodyBoldFont, Padding = new Padding(0, 6, 0, 0) }, 0, 2);
        layout.Controls.Add(txtReason, 1, 2);
        layout.Controls.Add(lblNote, 0, 3);
        layout.SetColumnSpan(lblNote, 2);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(14, 8, 14, 8) };
        var btnCancel = ClassicPageShell.CreateClassicButton("Hủy", 85, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnConfirm = ClassicPageShell.CreateClassicButton("Xác nhận chuyển giường", 195, ClassicButtonVariant.Warning, AppIcons.Act_Approve);
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnConfirm.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        btnBar.Controls.Add(btnCancel);
        btnBar.Controls.Add(btnConfirm);

        dlg.Controls.Add(layout);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (cboTarget.SelectedItem is not BedTransferOption chosen) return;

        await _dbGate.WaitAsync();
        Result<TransferInpatientBedResultDto> res;
        try
        {
            if (IsDisposed || Disposing) return;
            res = await _inpatientService.TransferBedAsync(
                _actorAccountId,
                new TransferInpatientBedRequest(admId, chosen.BedId, txtReason.Text.Trim()));
        }
        finally
        {
            _dbGate.Release();
        }

        if (IsDisposed || Disposing) return;
        if (!res.IsSuccess || res.Value is null)
        {
            MessageBox.Show(this, res.Error.Message ?? "Không thể chuyển giường.", "Lỗi chuyển giường", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var r = res.Value;
        await LoadBedsAsync();
        if (IsDisposed || Disposing) return;
        MessageBox.Show(
            this,
            $"Đã chuyển giường thành công cho hồ sơ {r.AdmissionCode}!\n\n" +
            $"• Giường cũ: {r.FromBedLabel} ({r.OldBedDailyRate:N0} đ/ngày)\n" +
            $"• Tạm tính chặng cũ: {r.ChargedAmountOnOldBed:N0} đ\n" +
            $"• Giường mới: {r.ToBedLabel} ({r.NewBedDailyRate:N0} đ/ngày)",
            "Chuyển giường thành công",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private sealed record BedTransferOption(int BedId, string Display)
    {
        public override string ToString() => Display;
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
