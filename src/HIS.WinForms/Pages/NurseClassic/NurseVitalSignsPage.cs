using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Trang Đo sinh hiệu (Triage) cho vai trò Điều dưỡng (Classic UI).
/// </summary>
public sealed class NurseVitalSignsPage : UserControl
{
    private readonly IVitalSignsService? _vitalSignsService;
    private readonly int _staffAccountId;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    private CheckBox _chkIncludeRecorded = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _dgvQueue = null!;

    private Label _lblPatientTitle = null!;
    private Label _lblPatientMeta = null!;
    private Label _lblRecordedInfo = null!;
    private Label _lblBmiValue = null!;
    private Label _lblRecordCount = null!;
    private Label _lblStatus = null!;

    private TextBox _txtPulse = null!;
    private TextBox _txtSysBp = null!;
    private TextBox _txtDiaBp = null!;
    private TextBox _txtTemp = null!;
    private TextBox _txtWeight = null!;
    private TextBox _txtRespRate = null!;
    private TextBox _txtSpo2 = null!;
    private TextBox _txtHeight = null!;
    private Button _btnSave = null!;
    private Button _btnInlineSave = null!;

    private IReadOnlyList<VitalSignsQueueItemDto> _items = Array.Empty<VitalSignsQueueItemDto>();
    private VitalSignsQueueItemDto? _selected;
    private bool _suppressSelectionChanged;

    public NurseVitalSignsPage(IVitalSignsService? vitalSignsService, int staffAccountId)
    {
        _vitalSignsService = vitalSignsService;
        _staffAccountId = staffAccountId;
        BuildLayout();
        Load += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, () => LoadQueueAsync(null), _lblStatus);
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

        // 0. Toolbar
        var (toolbar, toolbarSection) = NursePageHelper.CreateCompactToolbar(root);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);
        btnRefresh.Click += async (_, _) => await NursePageHelper.RunExclusiveAsync(this, _dbGate, () => LoadQueueAsync(_selected?.AppointmentId), _lblStatus);

        _btnSave = ClassicPageShell.CreateClassicButton("Lưu sinh hiệu", 135, ClassicButtonVariant.Success, AppIcons.Act_Save);
        _btnSave.Enabled = false;
        _btnSave.Click += async (_, _) =>
        {
            var target = _selected;
            if (target == null || _dbGate.CurrentCount == 0) return;
            await NursePageHelper.RunExclusiveAsync(this, _dbGate,
                () => ReferenceEquals(target, _selected) ? SaveVitalsAsync() : Task.CompletedTask, _lblStatus);
        };

        toolbar.Controls.Add(btnRefresh);
        toolbar.Controls.Add(_btnSave);

        // 1. Filter bar
        var filterBar = NursePageHelper.CreateFilterBar();
        ClassicThemeHelper.AttachPanelBorder(filterBar, ThemeColors.Divider, 1);

        _txtSearch = NursePageHelper.CreateSearchTextBox("Mã lịch, tên bệnh nhân, SĐT...", 300);
        _txtSearch.TextChanged += (_, _) => BindGrid(_selected?.AppointmentId);

        _chkIncludeRecorded = new CheckBox
        {
            Text = "Hiển thị cả lượt đã đo sinh hiệu",
            AutoSize = true,
            Checked = true,
            Font = UiHelper.BodyFont,
            ForeColor = ThemeColors.Text,
            Margin = new Padding(6, 4, 6, 4)
        };
        _chkIncludeRecorded.CheckedChanged += async (_, _) =>
            await NursePageHelper.RunExclusiveAsync(this, _dbGate, () => LoadQueueAsync(_selected?.AppointmentId), _lblStatus);

        filterBar.Controls.Add(ClassicPageShell.CreateFilterLabel("Tìm kiếm:"));
        filterBar.Controls.Add(_txtSearch);
        filterBar.Controls.Add(_chkIncludeRecorded);

        // 2. Two-column TableLayoutPanel (safe across all DPI/resizes)
        var mainColumns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.ContentBackground,
            Margin = new Padding(0)
        };
        mainColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
        mainColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
        mainColumns.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        _dgvQueue = NursePageHelper.CreateFramedClassicGrid(
            out var gridHost,
            new GridColumnSpec("STT", 60, 50, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("MaLich", 100, 85),
            new GridColumnSpec("BenhNhan", 155, 120),
            new GridColumnSpec("BacSi", 125, 95),
            new GridColumnSpec("Phong", 70, 55),
            new GridColumnSpec("TrangThai", 145, 115),
            new GridColumnSpec("SinhHieu", 80, 68));
        _dgvQueue.CurrentCellChanged += (_, _) =>
        {
            if (!_suppressSelectionChanged) OnGridSelectionChanged();
        };

        var leftSection = NursePageHelper.CreateStandaloneSection("Hàng chờ đo sinh hiệu", gridHost);
        leftSection.Margin = new Padding(0, 0, 8, 0);

        var rightSection = NursePageHelper.CreateStandaloneSection("Phiếu ghi nhận chỉ số sinh hiệu", BuildVitalsEditor());

        mainColumns.Controls.Add(leftSection, 0, 0);
        mainColumns.Controls.Add(rightSection, 1, 0);

        // 3. Footer
        var footer = NursePageHelper.CreateFooter(out _lblRecordCount, out _lblStatus);

        root.Controls.Add(toolbarSection, 0, 0);
        root.Controls.Add(filterBar, 0, 1);
        root.Controls.Add(mainColumns, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private Control BuildVitalsEditor()
    {
        var container = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = ThemeColors.PanelBackground
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            BackColor = ThemeColors.PanelBackground
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        var (editorToolbar, editorToolbarSection) = NursePageHelper.CreateCompactToolbar();
        editorToolbarSection.Margin = new Padding(2, 0, 2, 6);
        _btnInlineSave = ClassicPageShell.CreateClassicButton("Lưu & Chuyển bác sĩ", 175, ClassicButtonVariant.Success, AppIcons.Act_Save);
        _btnInlineSave.Enabled = false;
        _btnInlineSave.Click += (_, _) => _btnSave.PerformClick();
        var btnClearInputs = ClassicPageShell.CreateClassicButton("Xóa trắng", 105, ClassicButtonVariant.Default, AppIcons.Act_Close);
        btnClearInputs.Click += (_, _) => ClearNumericInputs();
        editorToolbar.Controls.Add(_btnInlineSave);
        editorToolbar.Controls.Add(btnClearInputs);

        editorToolbarSection.Dock = DockStyle.Top;

        var infoBox = NursePageHelper.CreateAutoInfoBanner(out _lblPatientTitle, out _lblPatientMeta, out _lblRecordedInfo);
        infoBox.Margin = new Padding(0, 0, 0, 6);
        _lblPatientTitle.Text = "Chưa chọn bệnh nhân";
        _lblPatientMeta.Text = "Chọn một lượt khám ở bảng bên trái để nhập sinh hiệu.";
        _lblRecordedInfo.Text = string.Empty;

        layout.Controls.Add(infoBox, 0, 1);
        layout.SetColumnSpan(infoBox, 2);

        _txtPulse = CreateVitalInput();
        _txtTemp = CreateVitalInput();
        _txtSysBp = CreateVitalInput();
        _txtDiaBp = CreateVitalInput();
        _txtWeight = CreateVitalInput();
        _txtHeight = CreateVitalInput();
        _txtRespRate = CreateVitalInput();
        _txtSpo2 = CreateVitalInput();

        _txtWeight.TextChanged += (_, _) => UpdateBmiPreview();
        _txtHeight.TextChanged += (_, _) => UpdateBmiPreview();

        AddField(layout, 2, 0, "Mạch (lần/phút) *", _txtPulse);
        AddField(layout, 2, 1, "Thân nhiệt (°C) *", _txtTemp);
        AddField(layout, 3, 0, "HA tâm thu (mmHg) *", _txtSysBp);
        AddField(layout, 3, 1, "HA tâm trương (mmHg) *", _txtDiaBp);
        AddField(layout, 4, 0, "Cân nặng (kg) *", _txtWeight);
        AddField(layout, 4, 1, "Chiều cao (cm)", _txtHeight);
        AddField(layout, 5, 0, "Nhịp thở (lần/phút)", _txtRespRate);
        AddField(layout, 5, 1, "SpO2 (%)", _txtSpo2);

        _lblBmiValue = new Label
        {
            AutoSize = true,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(4, 6, 4, 2),
            Text = "BMI ước tính: --",
            UseMnemonic = false
        };
        layout.Controls.Add(_lblBmiValue, 0, 6);
        layout.SetColumnSpan(_lblBmiValue, 2);

        UiHelper.AttachInputBorders(layout);
        container.Controls.Add(layout);
        var host = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.PanelBackground };
        host.Controls.Add(container);
        host.Controls.Add(editorToolbarSection);
        var fields = layout.Controls.OfType<TableLayoutPanel>().Where(c => layout.GetRow(c) is >= 2 and <= 5).ToArray();
        container.ClientSizeChanged += (_, _) =>
        {
            int columns = container.ClientSize.Width < TextRenderer.MeasureText("HA tâm trương (mmHg) *", UiHelper.BodyBoldFont).Width * 2 + 72 ? 1 : 2;
            if (layout.GetColumnSpan(infoBox) == columns) return;
            layout.SuspendLayout();
            layout.ColumnStyles[1].Width = columns == 1 ? 0 : 50;
            layout.SetColumnSpan(infoBox, columns);
            for (int i = 0; i < fields.Length; i++)
                layout.SetCellPosition(fields[i], new TableLayoutPanelCellPosition(i % columns, 2 + i / columns));
            layout.SetRow(_lblBmiValue, 2 + fields.Length / columns);
            layout.SetColumnSpan(_lblBmiValue, columns);
            layout.ResumeLayout(true);
        };
        return host;
    }

    private static TextBox CreateVitalInput()
    {
        var tb = NursePageHelper.CreateEditorTextBox();
        tb.MinimumSize = new Size(140, 32);
        return tb;
    }

    private static void AddField(TableLayoutPanel parent, int row, int col, string labelText, TextBox input)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(4, 2, col == 0 ? 12 : 4, 4),
            BackColor = ThemeColors.PanelBackground
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lbl = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Text = labelText,
            Font = UiHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(0, 0, 0, 2),
            UseMnemonic = false
        };
        panel.Controls.Add(lbl, 0, 0);
        panel.Controls.Add(input, 0, 1);
        UiHelper.AttachInputBorders(panel);
        parent.Controls.Add(panel, col, row);
    }

    private async Task LoadQueueAsync(int? selectAppointmentId)
    {
        if (_vitalSignsService == null || _staffAccountId <= 0)
        {
            _lblStatus.Text = "Thiếu dịch vụ sinh hiệu hoặc phiên đăng nhập.";
            return;
        }

        _lblStatus.Text = "Đang tải hàng chờ sinh hiệu...";
        var res = await _vitalSignsService.GetQueueAsync(_staffAccountId, _chkIncludeRecorded.Checked);
        if (IsDisposed || Disposing) return;

        if (!res.IsSuccess || res.Value == null)
        {
            _items = Array.Empty<VitalSignsQueueItemDto>();
            _suppressSelectionChanged = true;
            try { _dgvQueue.DataSource = null; }
            finally { _suppressSelectionChanged = false; }
            ClearForm();
            _lblStatus.Text = res.Error.Message;
            return;
        }

        _items = res.Value;
        BindGrid(selectAppointmentId);
        _lblStatus.Text = $"Có {_items.Count} lượt khám trong hàng chờ.";
    }

    private void BindGrid(int? selectAppointmentId)
    {
        if (IsDisposed || Disposing) return;

        string kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _items
            : _items.Where(x =>
                x.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || x.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || x.PhoneNumber.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        var rows = filtered.Select(x => new
        {
            x.AppointmentId,
            STT = x.QueueNumber ?? "-",
            MaLich = x.AppointmentCode,
            BenhNhan = x.PatientName,
            BacSi = x.DoctorName ?? "-",
            Phong = string.IsNullOrWhiteSpace(x.RoomName) ? "-" : x.RoomName,
            TrangThai = NursePageHelper.FormatAppointmentStatus(x.StatusId),
            SinhHieu = x.HasVitalSigns ? "Đã đo" : "Chưa đo"
        }).ToList();

        _suppressSelectionChanged = true;
        try
        {
            _dgvQueue.DataSource = rows;
            if (_dgvQueue.Columns.Contains("AppointmentId"))
                _dgvQueue.Columns["AppointmentId"]!.Visible = false;

            SetHeader("STT", "STT");
            SetHeader("MaLich", "Mã lịch");
            SetHeader("BenhNhan", "Bệnh nhân");
            SetHeader("BacSi", "Bác sĩ");
            SetHeader("Phong", "Phòng");
            SetHeader("TrangThai", "Trạng thái");
            SetHeader("SinhHieu", "Sinh hiệu");

            DataGridViewHelper.ApplySmartColumnSizing(_dgvQueue);
            _lblRecordCount.Text = $"Tổng số: {rows.Count} lượt";

            if (selectAppointmentId.HasValue)
            {
                _dgvQueue.ClearSelection();
                _dgvQueue.CurrentCell = null;
                foreach (DataGridViewRow r in _dgvQueue.Rows)
                {
                    if (r.Cells["AppointmentId"].Value is int id && id == selectAppointmentId.Value)
                    {
                        r.Selected = true;
                        _dgvQueue.CurrentCell = r.Cells["MaLich"];
                        break;
                    }
                }
            }
            else if (_dgvQueue.Rows.Count > 0 && _dgvQueue.Columns.Contains("MaLich"))
            {
                _dgvQueue.Rows[0].Selected = true;
                _dgvQueue.CurrentCell = _dgvQueue.Rows[0].Cells["MaLich"];
            }
        }
        finally
        {
            _suppressSelectionChanged = false;
        }

        OnGridSelectionChanged();
    }

    private void OnGridSelectionChanged()
    {
        if (IsDisposed || Disposing) return;
        if (!NursePageHelper.TryGetSelectedRowId(_dgvQueue, "AppointmentId", out int appointmentId))
        {
            ClearForm();
            return;
        }

        _selected = _items.FirstOrDefault(x => x.AppointmentId == appointmentId);
        if (_selected == null)
        {
            ClearForm();
            return;
        }

        _lblPatientTitle.Text = $"{_selected.PatientName} ({_selected.Gender}, {_selected.BirthDate:dd/MM/yyyy})";
        _lblPatientMeta.Text = $"Mã lịch: {_selected.AppointmentCode} · STT: {_selected.QueueNumber ?? "-"} · BS: {_selected.DoctorName ?? "-"} · Phòng: {_selected.RoomName ?? "-"}";

        var v = _selected.VitalSigns;
        if (v != null)
        {
            _lblRecordedInfo.Text = $"Đã đo lúc {v.RecordedAt:dd/MM/yyyy HH:mm} bởi {v.RecordedByNurseName ?? "Điều dưỡng"}";
            _txtPulse.Text = v.Pulse?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            _txtSysBp.Text = v.SystolicBp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            _txtDiaBp.Text = v.DiastolicBp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            _txtTemp.Text = v.Temperature?.ToString("0.0", CultureInfo.InvariantCulture) ?? string.Empty;
            _txtWeight.Text = v.Weight?.ToString("0.0", CultureInfo.InvariantCulture) ?? string.Empty;
            _txtHeight.Text = v.Height?.ToString("0.0", CultureInfo.InvariantCulture) ?? string.Empty;
            _txtRespRate.Text = v.RespiratoryRate?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            _txtSpo2.Text = v.Spo2?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        }
        else
        {
            _lblRecordedInfo.Text = "Chưa ghi nhận sinh hiệu cho lượt khám này.";
            ClearNumericInputs();
        }

        UpdateBmiPreview();
        _btnSave.Enabled = _btnInlineSave.Enabled = true;
    }

    private void ClearForm()
    {
        _selected = null;
        _btnSave.Enabled = _btnInlineSave.Enabled = false;
        _lblPatientTitle.Text = "Chưa chọn bệnh nhân";
        _lblPatientMeta.Text = "Chọn một lượt khám ở bảng bên trái để nhập sinh hiệu.";
        _lblRecordedInfo.Text = string.Empty;
        ClearNumericInputs();
        UpdateBmiPreview();
    }

    private void ClearNumericInputs()
    {
        _txtPulse.Clear();
        _txtSysBp.Clear();
        _txtDiaBp.Clear();
        _txtTemp.Clear();
        _txtWeight.Clear();
        _txtHeight.Clear();
        _txtRespRate.Clear();
        _txtSpo2.Clear();
    }

    private void UpdateBmiPreview()
    {
        if (TryParseDecimal(_txtWeight.Text, out var w) && w > 0
            && TryParseDecimal(_txtHeight.Text, out var h) && h > 0)
        {
            decimal hm = h.Value / 100m;
            decimal bmi = w.Value / (hm * hm);
            _lblBmiValue.Text = $"BMI ước tính: {bmi:0.0} kg/m²";
        }
        else
        {
            _lblBmiValue.Text = "BMI ước tính: --";
        }
    }

    private async Task SaveVitalsAsync()
    {
        var selected = _selected;
        if (_vitalSignsService == null || selected == null ||
            !NursePageHelper.TryGetSelectedRowId(_dgvQueue, "AppointmentId", out int id) ||
            id != selected.AppointmentId) return;

        if (!TryParseInt(_txtPulse.Text, out var pulse)
            || !TryParseInt(_txtSysBp.Text, out var sys)
            || !TryParseInt(_txtDiaBp.Text, out var dia)
            || !TryParseDecimal(_txtTemp.Text, out var temp)
            || !TryParseDecimal(_txtWeight.Text, out var weight)
            || !TryParseInt(_txtRespRate.Text, out var resp)
            || !TryParseInt(_txtSpo2.Text, out var spo2)
            || !TryParseDecimal(_txtHeight.Text, out var height))
        {
            MessageBox.Show(this, "Vui lòng kiểm tra định dạng số ở các trường sinh hiệu.", "Dữ liệu không hợp lệ",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var req = new RecordVitalSignsRequest
        {
            AppointmentId = selected.AppointmentId,
            Pulse = pulse,
            SystolicBp = sys,
            DiastolicBp = dia,
            Temperature = temp,
            Weight = weight,
            RespiratoryRate = resp,
            Spo2 = spo2,
            Height = height
        };

        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(req, new ValidationContext(req), errors, validateAllProperties: true))
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, errors.Select(e => e.ErrorMessage)),
                "Chỉ số sinh hiệu chưa hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _btnSave.Enabled = _btnInlineSave.Enabled = _dgvQueue.Enabled = _txtSearch.Enabled = false;
        try
        {
            var res = await _vitalSignsService.RecordOrUpdateAsync(_staffAccountId, req);
            if (IsDisposed || Disposing) return;

            if (!res.IsSuccess)
            {
                MessageBox.Show(this, res.Error.Message, "Không thể lưu sinh hiệu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _lblStatus.Text = res.Error.Message;
                return;
            }

            _lblStatus.Text = $"Đã lưu sinh hiệu cho {selected.PatientName}.";
            await LoadQueueAsync(selected.AppointmentId);
        }
        finally
        {
            if (!IsDisposed)
            {
                _dgvQueue.Enabled = _txtSearch.Enabled = true;
                _btnSave.Enabled = _btnInlineSave.Enabled = _selected != null;
            }
        }
    }

    private static bool TryParseInt(string text, out int? value)
    {
        text = text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            value = null;
            return true;
        }
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            value = parsed;
            return true;
        }
        value = null;
        return false;
    }

    private static bool TryParseDecimal(string text, out decimal? value)
    {
        text = text.Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            value = null;
            return true;
        }
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed))
        {
            value = parsed;
            return true;
        }
        value = null;
        return false;
    }

    private void SetHeader(string col, string header)
    {
        if (_dgvQueue.Columns.Contains(col))
            _dgvQueue.Columns[col]!.HeaderText = header;
    }
}
