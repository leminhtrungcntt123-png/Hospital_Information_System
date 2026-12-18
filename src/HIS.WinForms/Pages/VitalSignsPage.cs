using System.ComponentModel.DataAnnotations;
using System.Globalization;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages;

public sealed class VitalSignsPage : UserControl
{
    private readonly IVitalSignsService _vitalSignsService;
    private readonly int _staffAccountId;

    private readonly CheckBox _chkIncludeRecorded = new();
    private readonly Button _btnReload = new();
    private readonly Label _lblStatus = new();
    private readonly DataGridView _grid = new();

    private readonly Label _lblPatientTitle = new();
    private readonly Label _lblPatientMeta = new();
    private readonly Label _lblRecordedInfo = new();

    private readonly TextBox _txtPulse = new();
    private readonly TextBox _txtSysBp = new();
    private readonly TextBox _txtDiaBp = new();
    private readonly TextBox _txtTemp = new();
    private readonly TextBox _txtWeight = new();
    private readonly TextBox _txtRespRate = new();
    private readonly TextBox _txtSpo2 = new();
    private readonly TextBox _txtHeight = new();
    private readonly Button _btnSave = new();

    private IReadOnlyList<VitalSignsQueueItemDto> _items = [];
    private VitalSignsQueueItemDto? _selected;
    private bool _isBusy;

    public VitalSignsPage(IVitalSignsService vitalSignsService, int staffAccountId)
    {
        _vitalSignsService = vitalSignsService;
        _staffAccountId = staffAccountId;

        BackColor = Theme.Canvas;
        Font = new Font("Segoe UI", 9.5F);
        Padding = new Padding(16);

        BuildLayout();
        Load += async (_, _) => await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (_isBusy) return;
        _isBusy = true;
        SetBusy(true, "Đang tải hàng chờ sinh hiệu...");

        try
        {
            int? previousId = _selected?.AppointmentId;
            var result = await _vitalSignsService.GetQueueAsync(_staffAccountId, _chkIncludeRecorded.Checked);

            if (!result.IsSuccess || result.Value is null)
            {
                _items = [];
                _grid.Rows.Clear();
                ClearForm();
                SetStatus(result.Error.Message, isError: true);
                return;
            }

            _items = result.Value;
            BindGrid(previousId);
            SetStatus($"Có {_items.Count} lượt khám trong hàng chờ.", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Lỗi tải dữ liệu: {ex.Message}", isError: true);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Canvas
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Top header bar
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 48,
            BackColor = Theme.Canvas,
            Margin = new Padding(0, 0, 0, 10)
        };

        var title = new Label
        {
            Text = "Điều dưỡng & Nhập chỉ số sinh hiệu",
            Font = new Font("Segoe UI Semibold", 14F),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Location = new Point(0, 8)
        };

        _chkIncludeRecorded.Text = "Hiện cả ca đã đo";
        _chkIncludeRecorded.Checked = true;
        _chkIncludeRecorded.AutoSize = true;
        _chkIncludeRecorded.ForeColor = Theme.Text;
        _chkIncludeRecorded.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _chkIncludeRecorded.Location = new Point(header.Width - 260, 12);
        _chkIncludeRecorded.CheckedChanged += async (_, _) => await RefreshAsync();

        _btnReload.Text = "Làm mới";
        _btnReload.Size = new Size(96, 32);
        _btnReload.FlatStyle = FlatStyle.Flat;
        _btnReload.BackColor = Theme.Surface;
        _btnReload.ForeColor = Theme.Navy;
        _btnReload.FlatAppearance.BorderColor = Theme.LineDark;
        _btnReload.Cursor = Cursors.Hand;
        _btnReload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnReload.Location = new Point(header.Width - 100, 6);
        _btnReload.Click += async (_, _) => await RefreshAsync();

        header.Controls.AddRange([title, _chkIncludeRecorded, _btnReload]);

        // Main split container
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 12,
            BackColor = Theme.Canvas
        };
        split.HandleCreated += (_, _) =>
        {
            if (split.Width > 500)
            {
                split.SplitterDistance = (int)(split.Width * 0.56);
            }
        };

        // Left: Queue grid card
        var leftCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        ConfigureGrid();
        _lblStatus.AutoSize = true;
        _lblStatus.ForeColor = Theme.Muted;
        _lblStatus.Padding = new Padding(0, 8, 0, 0);

        leftLayout.Controls.Add(_grid, 0, 0);
        leftLayout.Controls.Add(_lblStatus, 0, 1);
        leftCard.Controls.Add(leftLayout);
        split.Panel1.Controls.Add(leftCard);

        // Right: Vital signs input card
        var rightCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(18), AutoScroll = true };
        var formLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2
        };
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _lblPatientTitle.Text = "Chọn một bệnh nhân bên trái";
        _lblPatientTitle.Font = new Font("Segoe UI Semibold", 12F);
        _lblPatientTitle.ForeColor = Theme.Navy;
        _lblPatientTitle.AutoSize = true;

        _lblPatientMeta.Text = "Thông tin lịch khám sẽ hiển thị tại đây.";
        _lblPatientMeta.ForeColor = Theme.Muted;
        _lblPatientMeta.AutoSize = true;
        _lblPatientMeta.Margin = new Padding(0, 2, 0, 6);

        _lblRecordedInfo.Text = string.Empty;
        _lblRecordedInfo.ForeColor = Theme.Green;
        _lblRecordedInfo.AutoSize = true;
        _lblRecordedInfo.Margin = new Padding(0, 0, 0, 10);

        formLayout.Controls.Add(_lblPatientTitle, 0, 0);
        formLayout.SetColumnSpan(_lblPatientTitle, 2);
        formLayout.Controls.Add(_lblPatientMeta, 0, 1);
        formLayout.SetColumnSpan(_lblPatientMeta, 2);
        formLayout.Controls.Add(_lblRecordedInfo, 0, 2);
        formLayout.SetColumnSpan(_lblRecordedInfo, 2);

        AddField(formLayout, 3, 0, "Mạch (lần/phút) *", _txtPulse, "30 – 220");
        AddField(formLayout, 3, 1, "Thân nhiệt (°C) *", _txtTemp, "34.0 – 43.0");
        AddField(formLayout, 4, 0, "Huyết áp tâm thu (mmHg) *", _txtSysBp, "50 – 260");
        AddField(formLayout, 4, 1, "Huyết áp tâm trương (mmHg) *", _txtDiaBp, "30 – 160");
        AddField(formLayout, 5, 0, "Cân nặng (kg) *", _txtWeight, "1.0 – 300.0");
        AddField(formLayout, 5, 1, "Chiều cao (cm)", _txtHeight, "30.0 – 250.0");
        AddField(formLayout, 6, 0, "Nhịp thở (lần/phút)", _txtRespRate, "8 – 60");
        AddField(formLayout, 6, 1, "SpO2 (%)", _txtSpo2, "50 – 100");

        _btnSave.Text = "Lưu chỉ số sinh hiệu";
        _btnSave.Height = 38;
        _btnSave.Dock = DockStyle.Top;
        _btnSave.Margin = new Padding(0, 14, 0, 0);
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.FlatAppearance.BorderSize = 0;
        _btnSave.BackColor = Theme.Blue;
        _btnSave.ForeColor = Color.White;
        _btnSave.Font = new Font("Segoe UI Semibold", 10F);
        _btnSave.Cursor = Cursors.Hand;
        _btnSave.Enabled = false;
        _btnSave.Click += async (_, _) => await SaveAsync();

        formLayout.Controls.Add(_btnSave, 0, 7);
        formLayout.SetColumnSpan(_btnSave, 2);

        rightCard.Controls.Add(formLayout);
        split.Panel2.Controls.Add(rightCard);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(split, 0, 1);
        Controls.Add(root);
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = Theme.Surface;
        _grid.BorderStyle = BorderStyle.None;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.ReadOnly = true;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.RowTemplate.Height = 34;

        _grid.Columns.Add("Queue", "STT");
        _grid.Columns.Add("Code", "Mã hẹn");
        _grid.Columns.Add("Patient", "Bệnh nhân");
        _grid.Columns.Add("Phone", "SĐT");
        _grid.Columns.Add("Doctor", "Bác sĩ / Phòng");
        _grid.Columns.Add("State", "Sinh hiệu");

        _grid.Columns["Queue"]!.FillWeight = 45;
        _grid.Columns["Code"]!.FillWeight = 85;
        _grid.Columns["Patient"]!.FillWeight = 135;
        _grid.Columns["Phone"]!.FillWeight = 85;
        _grid.Columns["Doctor"]!.FillWeight = 115;
        _grid.Columns["State"]!.FillWeight = 75;

        _grid.SelectionChanged += (_, _) => OnRowSelected();
    }

    private static void AddField(TableLayoutPanel panel, int row, int col, string labelText, TextBox textBox, string placeholder)
    {
        var box = new Panel { Dock = DockStyle.Fill, Height = 58, Padding = new Padding(0, 0, col == 0 ? 10 : 0, 6) };
        var lbl = new Label { Text = labelText, AutoSize = true, ForeColor = Theme.Text, Location = new Point(0, 0) };
        textBox.Location = new Point(0, 22);
        textBox.Width = 200;
        textBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        textBox.BorderStyle = BorderStyle.FixedSingle;
        textBox.PlaceholderText = placeholder;
        box.Controls.AddRange([lbl, textBox]);
        panel.Controls.Add(box, col, row);
    }

    private void BindGrid(int? selectAppointmentId)
    {
        _grid.Rows.Clear();
        int targetIndex = 0;

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            string doctorRoom = string.IsNullOrWhiteSpace(item.RoomName)
                ? item.DoctorName ?? "—"
                : $"{item.DoctorName ?? "—"} ({item.RoomName})";

            int idx = _grid.Rows.Add(
                item.QueueNumber ?? "—",
                item.AppointmentCode,
                item.PatientName,
                item.PhoneNumber,
                doctorRoom,
                item.HasVitalSigns ? "Đã đo" : "Chờ đo");

            _grid.Rows[idx].Tag = item;
            _grid.Rows[idx].Cells["State"].Style.ForeColor = item.HasVitalSigns ? Theme.Green : Theme.Amber;

            if (selectAppointmentId.HasValue && item.AppointmentId == selectAppointmentId.Value)
            {
                targetIndex = idx;
            }
        }

        if (_grid.Rows.Count > 0)
        {
            _grid.Rows[targetIndex].Selected = true;
            OnRowSelected();
        }
        else
        {
            ClearForm();
        }
    }

    private void OnRowSelected()
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not VitalSignsQueueItemDto item)
        {
            ClearForm();
            return;
        }

        _selected = item;
        _lblPatientTitle.Text = $"{item.PatientName} ({item.AppointmentCode})";
        _lblPatientMeta.Text = $"NS: {item.BirthDate:dd/MM/yyyy} · SĐT: {item.PhoneNumber} · STT: {item.QueueNumber ?? "—"}";

        var v = item.VitalSigns;
        _lblRecordedInfo.Text = v is null
            ? "Chưa có chỉ số sinh hiệu."
            : $"Đã đo lúc {v.RecordedAt:HH:mm dd/MM/yyyy} bởi {v.RecordedByNurseName ?? "Điều dưỡng"}";
        _lblRecordedInfo.ForeColor = v is null ? Theme.Amber : Theme.Green;

        _txtPulse.Text = v?.Pulse?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtSysBp.Text = v?.SystolicBp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtDiaBp.Text = v?.DiastolicBp?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtTemp.Text = v?.Temperature?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtWeight.Text = v?.Weight?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtRespRate.Text = v?.RespiratoryRate?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtSpo2.Text = v?.Spo2?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _txtHeight.Text = v?.Height?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

        _btnSave.Enabled = true;
    }

    private void ClearForm()
    {
        _selected = null;
        _lblPatientTitle.Text = "Chọn một bệnh nhân bên trái";
        _lblPatientMeta.Text = "Thông tin lịch khám sẽ hiển thị tại đây.";
        _lblRecordedInfo.Text = string.Empty;
        foreach (var tb in new[] { _txtPulse, _txtSysBp, _txtDiaBp, _txtTemp, _txtWeight, _txtRespRate, _txtSpo2, _txtHeight })
        {
            tb.Text = string.Empty;
        }
        _btnSave.Enabled = false;
    }

    private async Task SaveAsync()
    {
        if (_isBusy || _selected is null) return;

        if (!TryParseOptionalInt(_txtPulse.Text, out int? pulse)
            || !TryParseOptionalInt(_txtSysBp.Text, out int? sysBp)
            || !TryParseOptionalInt(_txtDiaBp.Text, out int? diaBp)
            || !TryParseOptionalDecimal(_txtTemp.Text, out decimal? temp)
            || !TryParseOptionalDecimal(_txtWeight.Text, out decimal? weight)
            || !TryParseOptionalInt(_txtRespRate.Text, out int? respRate)
            || !TryParseOptionalInt(_txtSpo2.Text, out int? spo2)
            || !TryParseOptionalDecimal(_txtHeight.Text, out decimal? height))
        {
            MessageBox.Show(this, "Vui lòng nhập đúng định dạng số cho các chỉ số sinh hiệu.", "Dữ liệu không hợp lệ",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var request = new RecordVitalSignsRequest
        {
            AppointmentId = _selected.AppointmentId,
            Pulse = pulse,
            SystolicBp = sysBp,
            DiastolicBp = diaBp,
            Temperature = temp,
            Weight = weight,
            RespiratoryRate = respRate,
            Spo2 = spo2,
            Height = height
        };

        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true))
        {
            MessageBox.Show(this, string.Join("\n", errors.Select(e => "• " + e.ErrorMessage)),
                "Kiểm tra chỉ số sinh hiệu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _isBusy = true;
        SetBusy(true, "Đang lưu sinh hiệu...");
        try
        {
            var result = await _vitalSignsService.RecordOrUpdateAsync(_staffAccountId, request);
            if (!result.IsSuccess)
            {
                MessageBox.Show(this, result.Error.Message, "Không thể lưu sinh hiệu",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetStatus(result.Error.Message, isError: true);
                return;
            }

            SetStatus($"Đã lưu sinh hiệu cho {_selected.PatientName}.", isError: false);
            _isBusy = false;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi hệ thống", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus($"Lỗi lưu dữ liệu: {ex.Message}", isError: true);
        }
        finally
        {
            _isBusy = false;
            SetBusy(false);
        }
    }

    private static bool TryParseOptionalInt(string raw, out int? value)
    {
        raw = raw.Trim();
        if (raw.Length == 0) { value = null; return true; }
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            value = parsed;
            return true;
        }
        value = null;
        return false;
    }

    private static bool TryParseOptionalDecimal(string raw, out decimal? value)
    {
        raw = raw.Trim().Replace(',', '.');
        if (raw.Length == 0) { value = null; return true; }
        if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed))
        {
            value = parsed;
            return true;
        }
        value = null;
        return false;
    }

    private void SetBusy(bool busy, string? message = null)
    {
        UseWaitCursor = busy;
        _btnReload.Enabled = !busy;
        _chkIncludeRecorded.Enabled = !busy;
        _btnSave.Enabled = !busy && _selected is not null;
        if (message is not null) SetStatus(message, isError: false);
    }

    private void SetStatus(string message, bool isError)
    {
        _lblStatus.Text = message;
        _lblStatus.ForeColor = isError ? Theme.Red : Theme.Muted;
    }
}
