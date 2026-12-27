using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Dialogs;

/// <summary>
/// Hộp thoại tiếp nhận bệnh nhân cấp cứu trực tiếp tại phòng khám/cấp cứu (phong cách Classic).
/// </summary>
public sealed class EmergencyAdmitDialog : Form
{
    private readonly TextBox _txtName = new() { PlaceholderText = "Nhập họ tên bệnh nhân..." };
    private readonly DateTimePicker _dtpDob = new() { Format = DateTimePickerFormat.Short, Value = new DateTime(1990, 1, 1) };
    private readonly ComboBox _cboGender = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtPhone = new() { PlaceholderText = "Số điện thoại liên hệ (nếu có)" };
    private readonly TextBox _txtReason = new() { Multiline = true, Height = 88, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Tình trạng cấp cứu / lý do tiếp nhận..." };

    public AdmitEmergencyRequest? ResultRequest { get; private set; }

    public EmergencyAdmitDialog()
    {
        Text = "Tiếp nhận bệnh nhân Cấp cứu khẩn";
        Size = new Size(860, 640);
        MinimumSize = new Size(780, 600);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        BackColor = ThemeColors.ContentBackground;
        Font = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        UiHelper.ApplyDarkBlueTitleBar(this);

        var topAccent = new Panel
        {
            Dock = DockStyle.Top,
            Height = 5,
            BackColor = ThemeColors.TopNavBackground
        };

        var cardHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 14, 20, 12),
            BackColor = ThemeColors.ContentBackground
        };
        var card = ClassicDialogChrome.CreateCard("Thông tin bệnh nhân cấp cứu", AppIcons.Kpi_Patients, out var bodyHost);
        card.Margin = new Padding(0);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(2, 2, 4, 4),
            BackColor = ThemeColors.PanelBackground
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        void AddRow(int row, string label, Control ctrl)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Margin = new Padding(0, 10, 16, 8),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                UseMnemonic = false
            }, 0, row);
            UiHelper.StyleInputControl(ctrl);
            ctrl.Font = new Font("Segoe UI", 10.5F);
            ctrl.Dock = DockStyle.Fill;
            ctrl.Margin = new Padding(4, 7, 4, 14);
            grid.Controls.Add(ctrl, 1, row);
        }

        _cboGender.Items.AddRange(["Nam", "Nữ", "Khác"]);
        _cboGender.SelectedIndex = 0;

        AddRow(0, "Họ và tên *:", _txtName);
        AddRow(1, "Ngày sinh:", _dtpDob);
        AddRow(2, "Giới tính:", _cboGender);
        AddRow(3, "Số điện thoại:", _txtPhone);
        AddRow(4, "Tình trạng cấp cứu:", _txtReason);

        UiHelper.AttachInputBorders(grid);
        bodyHost.AutoScroll = true;
        bodyHost.Controls.Add(grid);
        cardHost.Controls.Add(card);

        var btnCancel = ClassicPageShell.CreateClassicButton("Đóng", 110, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnSave = ClassicPageShell.CreateClassicButton("Tiếp nhận Cấp cứu", 190, ClassicButtonVariant.Danger, AppIcons.Act_Approve);
        btnCancel.Margin = new Padding(10, 0, 0, 0);
        btnSave.Margin = new Padding(0);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                MessageBox.Show(this, "Vui lòng nhập họ tên bệnh nhân.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtName.Focus();
                return;
            }
            var gender = _cboGender.SelectedIndex switch
            {
                0 => Gender.Male,
                1 => Gender.Female,
                _ => Gender.Other
            };
            ResultRequest = new AdmitEmergencyRequest(
                null,
                _txtName.Text.Trim(),
                DateOnly.FromDateTime(_dtpDob.Value),
                gender,
                _txtPhone.Text.Trim(),
                _txtReason.Text.Trim());
            DialogResult = DialogResult.OK;
        };

        var btnBar = ClassicDialogChrome.CreateFooterBar(
            "",
            btnCancel,
            btnSave);

        Controls.Add(cardHost);
        Controls.Add(topAccent);
        Controls.Add(btnBar);
        cardHost.BringToFront();

        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}

/// <summary>
/// Hộp thoại quản lý hồ sơ phẫu thuật và theo dõi hồi phục hậu phẫu cho một bệnh án (phong cách Classic).
/// </summary>
public sealed class SurgeryRecoveryDialog : Form
{
    private readonly IDoctorService _doctorService;
    private readonly int _actorId;
    private readonly int _surgeonId;
    private readonly DepartmentMedicalRecordDto _record;
    private readonly List<SurgeryRecordDto> _items = [];

    private DataGridView _dgv = null!;
    private TextBox _txtProcedure = null!;
    private ComboBox _cboSurgeryType = null!;
    private ComboBox _cboAnesthesia = null!;
    private DateTimePicker _dtpStart = null!;
    private DateTimePicker _dtpEnd = null!;
    private CheckBox _chkHasEnd = null!;
    private TextBox _txtFindings = null!;
    private TextBox _txtComplications = null!;
    private TextBox _txtRecoveryRoom = null!;
    private ComboBox _cboRecoveryStatus = null!;
    private TextBox _txtRecoveryNotes = null!;
    private int? _editingId;

    public bool HasChanges { get; private set; }

    public SurgeryRecoveryDialog(IDoctorService doctorService, int actorId, int surgeonId, DepartmentMedicalRecordDto record)
    {
        _doctorService = doctorService;
        _actorId = actorId;
        _surgeonId = surgeonId;
        _record = record;

        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
        Text = $"Phẫu thuật & Hồi phục — BA #{record.RecordId} ({record.PatientName})";
        Size = new Size(Math.Min(1560, Math.Max(1280, wa.Width - 24)), Math.Min(940, Math.Max(800, wa.Height - 24)));
        MinimumSize = new Size(1200, 740);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        BackColor = ThemeColors.ContentBackground;
        Font = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        UiHelper.ApplyDarkBlueTitleBar(this);

        BuildLayout();
        Load += async (_, _) => await RunExclusiveAsync(LoadListAsync);
        FormClosing += (_, e) =>
        {
            if (_busy) e.Cancel = true;
        };
    }

    private void BuildLayout()
    {
        var topAccent = new Panel
        {
            Dock = DockStyle.Top,
            Height = 5,
            BackColor = ThemeColors.TopNavBackground
        };

        var summaryHost = ClassicDialogChrome.CreateSummaryBanner(
            $"Bệnh nhân: {_record.PatientName} ({_record.Age} tuổi, {_record.Gender})   •   Mã bệnh án: #{_record.RecordId}   •   Mã hẹn: {_record.AppointmentCode}   •   Chẩn đoán: {_record.DiagnosisDesc}",
            AppIcons.Side_Appointments);

        var mainSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(12, 8, 12, 12),
            BackColor = ThemeColors.ContentBackground
        };
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
        mainSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        // --- LEFT CARD: Danh sách ca phẫu thuật ---
        var btnNew = ClassicDialogChrome.CreateHeaderAction("Thêm ca mới", AppIcons.Act_Add, ThemeColors.DarkBlue, ThemeColors.PrimaryBlue);
        btnNew.Click += (_, _) => ClearEditor();

        var leftCard = ClassicDialogChrome.CreateCard("Danh sách ca phẫu thuật", AppIcons.Side_Appointments, out var leftBody, [btnNew]);
        leftBody.Padding = new Padding(14, 14, 14, 14);

        _dgv = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            ColumnHeadersHeight = 38
        };
        _dgv.RowTemplate.Height = 36;
        DataGridViewHelper.ConfigureGrid(_dgv);
        _dgv.DefaultCellStyle.Padding = new Padding(6, 4, 6, 4);
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Mã", FillWeight = 12, MinimumWidth = 48 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "ProcedureName", HeaderText = "Tên phẫu thuật / thủ thuật", FillWeight = 38, MinimumWidth = 140 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "StartTime", HeaderText = "Bắt đầu", FillWeight = 22, MinimumWidth = 95 });
        _dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "RecoveryStatus", HeaderText = "Hồi phục", FillWeight = 28, MinimumWidth = 110 });
        _dgv.SelectionChanged += (_, _) => LoadSelectedIntoEditor();
        leftBody.Controls.Add(_dgv);

        // --- RIGHT CARD: Chi tiết phẫu thuật & hồi phục ---
        var rightCard = ClassicDialogChrome.CreateCard("Thông tin phẫu thuật & Hồi phục hậu phẫu", AppIcons.Act_Edit, out var rightBody);
        rightBody.Padding = new Padding(20, 16, 20, 16);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 7,
            Padding = new Padding(2, 2, 4, 4),
            BackColor = ThemeColors.PanelBackground
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

        _txtProcedure = new TextBox { PlaceholderText = "Ví dụ: Phẫu thuật nội soi cắt ruột thừa..." };
        _cboSurgeryType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboSurgeryType.Items.AddRange(["Phẫu thuật phiên", "Phẫu thuật cấp cứu", "Thủ thuật"]);
        _cboSurgeryType.SelectedIndex = 0;

        _cboAnesthesia = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown };
        _cboAnesthesia.Items.AddRange(["Gây mê nội khí quản", "Gây tê tủy sống", "Gây tê tại chỗ", "Tiền mê"]);
        _cboAnesthesia.SelectedIndex = 0;

        _dtpStart = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Now };
        _dtpEnd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy HH:mm", Value = DateTime.Now.AddHours(1), Enabled = false };
        _chkHasEnd = new CheckBox
        {
            Text = "Kết thúc lúc:",
            AutoSize = true,
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(14, 10, 8, 8),
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue
        };
        _chkHasEnd.CheckedChanged += (_, _) => _dtpEnd.Enabled = _chkHasEnd.Checked;

        _txtFindings = new TextBox { Multiline = true, Height = 76, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Tường trình diễn biến phẫu thuật..." };
        _txtComplications = new TextBox { Multiline = true, Height = 58, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Không có / Mô tả tai biến nếu có..." };
        _txtRecoveryRoom = new TextBox { PlaceholderText = "Ví dụ: Hồi sức 1 / Phòng hậu phẫu A" };
        _cboRecoveryStatus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cboRecoveryStatus.Items.AddRange(["Đang hồi tỉnh", "Đang hồi phục", "Ổn định", "Theo dõi đặc biệt", "Chuyển khoa", "Ổn định - Đủ điều kiện xuất viện"]);
        _cboRecoveryStatus.SelectedIndex = 0;
        _txtRecoveryNotes = new TextBox { Multiline = true, Height = 76, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Sinh hiệu hậu phẫu, đau vết mổ, y lệnh chăm sóc..." };

        Label MakeLabel(string text, bool isRightCol = false) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(isRightCol ? 14 : 0, 10, 10, 8),
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false
        };

        void StyleGridControl(Control ctrl)
        {
            UiHelper.StyleInputControl(ctrl);
            ctrl.Font = new Font("Segoe UI", 10.5F);
            ctrl.Dock = DockStyle.Fill;
            ctrl.Margin = new Padding(4, 7, 4, 12);
        }

        int row = 0;
        void AddFullRow(string label, Control ctrl)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(MakeLabel(label), 0, row);
            StyleGridControl(ctrl);
            grid.Controls.Add(ctrl, 1, row);
            grid.SetColumnSpan(ctrl, 3);
            row++;
        }

        void AddPairRow(string label1, Control ctrl1, string label2, Control ctrl2)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(MakeLabel(label1), 0, row);
            StyleGridControl(ctrl1);
            grid.Controls.Add(ctrl1, 1, row);
            grid.Controls.Add(MakeLabel(label2, true), 2, row);
            StyleGridControl(ctrl2);
            grid.Controls.Add(ctrl2, 3, row);
            row++;
        }

        AddFullRow("Tên phẫu thuật *:", _txtProcedure);
        AddPairRow("Loại phẫu thuật:", _cboSurgeryType, "Phương pháp vô cảm:", _cboAnesthesia);

        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(MakeLabel("Thời gian bắt đầu:"), 0, row);
        StyleGridControl(_dtpStart);
        grid.Controls.Add(_dtpStart, 1, row);
        grid.Controls.Add(_chkHasEnd, 2, row);
        StyleGridControl(_dtpEnd);
        grid.Controls.Add(_dtpEnd, 3, row);
        row++;

        AddFullRow("Tường trình PT:", _txtFindings);
        AddFullRow("Biến chứng / Tai biến:", _txtComplications);
        AddPairRow("Phòng hồi tỉnh:", _txtRecoveryRoom, "Trạng thái hồi phục:", _cboRecoveryStatus);
        AddFullRow("Theo dõi hồi phục:", _txtRecoveryNotes);

        UiHelper.AttachInputBorders(grid);
        rightBody.AutoScroll = true;
        rightBody.Controls.Add(grid);

        mainSplit.Controls.Add(leftCard, 0, 0);
        mainSplit.Controls.Add(rightCard, 1, 0);

        var btnClose = ClassicPageShell.CreateClassicButton("Đóng", 110, ClassicButtonVariant.Default, AppIcons.Act_Close);
        var btnSave = ClassicPageShell.CreateClassicButton("Lưu hồ sơ PT", 155, ClassicButtonVariant.Success, AppIcons.Act_Save);
        btnClose.Margin = new Padding(10, 0, 0, 0);
        btnSave.Margin = new Padding(0);
        btnClose.Click += (_, _) => Close();
        btnSave.Click += async (_, _) => await RunExclusiveAsync(SaveAsync);

        var btnBar = ClassicDialogChrome.CreateFooterBar(
            "",
            btnClose,
            btnSave);

        Controls.Add(mainSplit);
        Controls.Add(summaryHost);
        Controls.Add(topAccent);
        Controls.Add(btnBar);
        mainSplit.BringToFront();
        CancelButton = btnClose;
    }

    private bool _busy;

    // The dialog borrows its parent operation's scope until ShowDialog returns.
    private async Task RunExclusiveAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            Enabled = false;
            await action();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError($"SurgeryRecoveryDialog: {ex.GetType().Name}");
            MessageBox.Show(this, "Không thể hoàn tất thao tác. Vui lòng kiểm tra lại hồ sơ.", "Phẫu thuật");
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) Enabled = true;
        }
    }

    private async Task LoadListAsync()
    {
        var list = await _doctorService.GetSurgeryRecordsAsync(_record.RecordId);
        _items.Clear();
        _items.AddRange(list);

        _dgv.Rows.Clear();
        foreach (var s in _items)
        {
            _dgv.Rows.Add(s.Id, s.ProcedureName, s.SurgeryStartTime.ToString("dd/MM HH:mm"), s.RecoveryStatus);
        }

        if (_items.Count > 0)
        {
            _dgv.Rows[0].Selected = true;
            LoadSelectedIntoEditor();
        }
        else
        {
            ClearEditor();
        }
    }

    private void LoadSelectedIntoEditor()
    {
        if (_dgv.SelectedRows.Count == 0) return;
        if (!int.TryParse(_dgv.SelectedRows[0].Cells["Id"].Value?.ToString(), out int id)) return;
        var item = _items.FirstOrDefault(x => x.Id == id);
        if (item == null) return;

        _editingId = item.Id;
        _txtProcedure.Text = item.ProcedureName;
        SelectComboValue(_cboSurgeryType, item.SurgeryType);
        _cboAnesthesia.Text = item.AnesthesiaMethod ?? "Gây mê nội khí quản";
        _dtpStart.Value = item.SurgeryStartTime;
        _chkHasEnd.Checked = item.SurgeryEndTime.HasValue;
        _dtpEnd.Value = item.SurgeryEndTime ?? item.SurgeryStartTime.AddHours(1);
        _txtFindings.Text = item.OperativeFindings ?? "";
        _txtComplications.Text = item.Complications ?? "";
        _txtRecoveryRoom.Text = item.RecoveryRoom ?? "";
        SelectComboValue(_cboRecoveryStatus, item.RecoveryStatus);
        _txtRecoveryNotes.Text = item.RecoveryNotes ?? "";
    }

    private void ClearEditor()
    {
        _editingId = null;
        _dgv.ClearSelection();
        _txtProcedure.Text = "";
        _cboSurgeryType.SelectedIndex = 0;
        _cboAnesthesia.SelectedIndex = 0;
        _dtpStart.Value = DateTime.Now;
        _chkHasEnd.Checked = false;
        _dtpEnd.Value = DateTime.Now.AddHours(1);
        _txtFindings.Text = "";
        _txtComplications.Text = "";
        _txtRecoveryRoom.Text = "";
        _cboRecoveryStatus.SelectedIndex = 0;
        _txtRecoveryNotes.Text = "";
        _txtProcedure.Focus();
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(_txtProcedure.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập tên phẫu thuật / thủ thuật.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtProcedure.Focus();
            return;
        }

        DateTime? endTime = _chkHasEnd.Checked ? _dtpEnd.Value : null;
        if (endTime.HasValue && endTime.Value < _dtpStart.Value)
        {
            MessageBox.Show(this, "Thời gian kết thúc không được nhỏ hơn thời gian bắt đầu.", "Dữ liệu không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var req = new SaveSurgeryRecordRequest(
            _editingId,
            _record.RecordId,
            _surgeonId,
            _txtProcedure.Text.Trim(),
            _cboSurgeryType.SelectedItem?.ToString(),
            _cboAnesthesia.Text.Trim(),
            _dtpStart.Value,
            endTime,
            _txtFindings.Text.Trim(),
            _txtComplications.Text.Trim(),
            _txtRecoveryRoom.Text.Trim(),
            _cboRecoveryStatus.SelectedItem?.ToString() ?? "Đang hồi tỉnh",
            _txtRecoveryNotes.Text.Trim());

        var res = await _doctorService.SaveSurgeryRecordAsync(_actorId, req);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error?.Message ?? "Không thể lưu hồ sơ phẫu thuật.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        HasChanges = true;
        await LoadListAsync();
        MessageBox.Show(this, "Đã lưu hồ sơ phẫu thuật và theo dõi hồi phục.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void SelectComboValue(ComboBox combo, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (string.Equals(combo.Items[i]?.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        combo.Items.Add(value);
        combo.SelectedIndex = combo.Items.Count - 1;
    }
}

/// <summary>
/// Thành phần khung chuẩn Classic (summary banner gradient, card viền xanh + header gradient, footer bar) dùng chung cho các dialog.
/// </summary>
file static class ClassicDialogChrome
{
    public static Panel CreateSummaryBanner(string summaryText, Image? summaryIcon)
    {
        var summaryHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = 68,
            Padding = new Padding(20, 12, 20, 4),
            BackColor = ThemeColors.ContentBackground
        };
        var summaryBar = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 4, 14, 4),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(summaryBar, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(summaryBar, ThemeColors.PrimaryBlue, 2);
        var summaryLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30F));
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        summaryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        summaryLayout.Controls.Add(new PictureBox
        {
            Image = summaryIcon != null ? UiHelper.ResizeIcon(summaryIcon, 20) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        summaryLayout.Controls.Add(new Label
        {
            Text = summaryText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            UseMnemonic = false
        }, 1, 0);
        summaryBar.Controls.Add(summaryLayout);
        summaryHost.Controls.Add(summaryBar);
        return summaryHost;
    }

    public static Panel CreateCard(string title, Image? icon, out Panel bodyHost, Control[]? headerActions = null)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(2),
            Margin = new Padding(8),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

        var hdr = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(12, 0, 10, 0), BackColor = ThemeColors.GridHeaderBackground };
        UiHelper.AttachGradientBackground(hdr, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom, ThemeColors.PrimaryBlue);

        var titleWrap = new TableLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        titleWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
        titleWrap.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        titleWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        titleWrap.Controls.Add(new PictureBox
        {
            Image = icon != null ? UiHelper.ResizeIcon(icon, 20) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        titleWrap.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(0),
            UseMnemonic = false
        }, 1, 0);
        hdr.Controls.Add(titleWrap);

        if (headerActions is { Length: > 0 })
        {
            var actionFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };
            actionFlow.Controls.AddRange(headerActions);
            hdr.Controls.Add(actionFlow);
        }

        bodyHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 16, 20, 16),
            BackColor = ThemeColors.PanelBackground
        };

        card.Controls.Add(bodyHost);
        card.Controls.Add(hdr);
        bodyHost.BringToFront();
        return card;
    }

    public static Button CreateHeaderAction(string text, Image? icon, Color foreColor, Color borderColor)
    {
        var btn = new Button
        {
            Text = text,
            Image = icon != null ? UiHelper.ResizeIcon(icon, 15) : null,
            ImageAlign = ContentAlignment.MiddleLeft,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = true,
            Height = 28,
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(6, 7, 0, 7),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = foreColor,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseMnemonic = false
        };
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = borderColor;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.SoftBlueSurface;
        return btn;
    }

    public static TableLayoutPanel CreateFooterBar(string hintText, params Control[] rightToLeftButtons)
    {
        var btnBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(20, 11, 20, 11),
            BackColor = ThemeColors.PanelBackground
        };
        btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        btnBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Border, 1);
            e.Graphics.DrawLine(pen, 0, 0, btnBar.Width, 0);
        };
        btnBar.Controls.Add(new Label
        {
            Text = hintText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Italic),
            ForeColor = ThemeColors.DarkBlue,
            UseMnemonic = false
        }, 0, 0);

        var btnFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0)
        };
        btnFlow.Controls.AddRange(rightToLeftButtons);
        btnBar.Controls.Add(btnFlow, 1, 0);
        return btnBar;
    }
}
