using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.WinForms.Dialogs;

public sealed class WalkInReceptionDialog : Form
{
    private readonly IReadOnlyList<ReceptionSchedule> _schedules;
    private readonly IReadOnlyList<ReceptionPatient> _patients;

    private readonly RadioButton _radExisting = new();
    private readonly RadioButton _radNew = new();
    private readonly ComboBox _cboPatient = new();

    private readonly TextBox _txtFullName = new();
    private readonly DateTimePicker _dtDob = new();
    private readonly ComboBox _cboGender = new();
    private readonly TextBox _txtPhone = new();
    private readonly TextBox _txtNationalId = new();
    private readonly TextBox _txtAddress = new();
    private readonly TextBox _txtAllergies = new();

    private readonly ComboBox _cboSchedule = new();
    private readonly ComboBox _cboPriority = new();
    private readonly Label _lblAgeSuggestion = new();
    private readonly TextBox _txtReason = new();
    private readonly CheckBox _chkVerified = new();

    public WalkInReceptionRequest? ResultRequest { get; private set; }

    public WalkInReceptionDialog(
        IReadOnlyList<ReceptionSchedule> schedules,
        IReadOnlyList<ReceptionPatient> matchedPatients)
    {
        _schedules = schedules;
        _patients = matchedPatients;

        Text = "Đăng ký khám trực tiếp (Walk-in · Nhánh B)";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        Size = new Size(680, 700);
        BackColor = ThemeColors.PanelBackground;
        Font = UiHelper.BodyFont;

        BuildLayout();
        TogglePatientMode();
        ApplyAgePrioritySuggestion();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 14, 16, 12),
            AutoScrollMargin = new Size(0, 10),
            ColumnCount = 2,
            AutoScroll = true
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        // Patient mode selector
        var modePanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
        _radExisting.Text = "Chọn bệnh nhân đã có";
        _radExisting.AutoSize = true;
        _radExisting.Enabled = _patients.Count > 0;
        _radExisting.Checked = _patients.Count > 0;
        _radExisting.CheckedChanged += (_, _) =>
        {
            TogglePatientMode();
            ApplyAgePrioritySuggestion();
        };

        _radNew.Text = "Tạo hồ sơ bệnh nhân mới";
        _radNew.AutoSize = true;
        _radNew.Checked = _patients.Count == 0;
        _radNew.Margin = new Padding(16, 0, 0, 0);
        _radNew.CheckedChanged += (_, _) =>
        {
            TogglePatientMode();
            ApplyAgePrioritySuggestion();
        };

        modePanel.Controls.AddRange([_radExisting, _radNew]);
        root.Controls.Add(modePanel, 0, 0);
        root.SetColumnSpan(modePanel, 2);

        // Existing patient dropdown
        _cboPatient.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var p in _patients)
        {
            _cboPatient.Items.Add($"{p.Name} · {p.BirthDate:dd/MM/yyyy} · {p.Phone}");
        }
        if (_cboPatient.Items.Count > 0) _cboPatient.SelectedIndex = 0;
        _cboPatient.SelectedIndexChanged += (_, _) => ApplyAgePrioritySuggestion();
        AddFullRow(root, 1, "Hồ sơ bệnh nhân", _cboPatient);

        // New patient fields
        _dtDob.Format = DateTimePickerFormat.Custom;
        _dtDob.CustomFormat = "dd/MM/yyyy";
        _dtDob.Value = DateTime.Today.AddYears(-25);
        _dtDob.ValueChanged += (_, _) => ApplyAgePrioritySuggestion();

        _cboGender.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboGender.Items.AddRange(["Nam", "Nữ", "Khác"]);
        _cboGender.SelectedIndex = 0;

        AddCell(root, 2, 0, "Họ và tên *", _txtFullName);
        AddCell(root, 2, 1, "Số điện thoại *", _txtPhone);
        AddCell(root, 3, 0, "Ngày sinh *", _dtDob);
        AddCell(root, 3, 1, "Giới tính *", _cboGender);
        AddCell(root, 4, 0, "CCCD / CMND", _txtNationalId);
        AddCell(root, 4, 1, "Địa chỉ", _txtAddress);
        AddFullRow(root, 5, "Tiền sử dị ứng", _txtAllergies);

        // Visit fields
        _cboSchedule.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var s in _schedules)
        {
            _cboSchedule.Items.Add(s.Label);
        }
        if (_cboSchedule.Items.Count > 0) _cboSchedule.SelectedIndex = 0;
        AddFullRow(root, 6, "Ca khám / Bác sĩ đang trực *", _cboSchedule);

        _cboPriority.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var opt in QueuePriorityRules.Options)
        {
            _cboPriority.Items.Add(opt.Label);
        }
        _cboPriority.SelectedIndex = 0;
        AddFullRow(root, 7, "Nhóm ưu tiên (Luật KBCB 2023)", _cboPriority);

        _lblAgeSuggestion.AutoSize = true;
        _lblAgeSuggestion.MaximumSize = new Size(600, 0);
        _lblAgeSuggestion.BackColor = ThemeColors.SoftBlueSurface;
        _lblAgeSuggestion.ForeColor = ThemeColors.DarkBlue;
        _lblAgeSuggestion.Font = UiHelper.BodyBoldFont;
        _lblAgeSuggestion.Padding = new Padding(8, 5, 8, 5);
        _lblAgeSuggestion.Margin = new Padding(2, 2, 2, 6);
        _lblAgeSuggestion.Visible = false;
        root.Controls.Add(_lblAgeSuggestion, 0, 8);
        root.SetColumnSpan(_lblAgeSuggestion, 2);

        AddFullRow(root, 9, "Lý do khám", _txtReason);

        _chkVerified.Text = "Đã đối chiếu giấy tờ tùy thân (CCCD / BHYT)";
        _chkVerified.AutoSize = true;
        _chkVerified.Checked = true;
        _chkVerified.Margin = new Padding(0, 6, 0, 8);
        root.Controls.Add(_chkVerified, 0, 10);
        root.SetColumnSpan(_chkVerified, 2);

        // Action buttons pinned at the bottom of the dialog so they stay visible at 125%+ DPI
        var btnOk = Pages.AdminClassic.ClassicPageShell.CreateClassicButton("Đăng ký & Cấp STT (B)", 195, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        btnOk.UseMnemonic = false;
        btnOk.Margin = new Padding(8, 0, 0, 0);
        btnOk.Click += OnSubmit;

        var btnCancel = Pages.AdminClassic.ClassicPageShell.CreateClassicButton("Hủy", 96, ClassicButtonVariant.Default, AppIcons.Act_Close);
        btnCancel.Margin = new Padding(0);
        btnCancel.DialogResult = DialogResult.Cancel;

        var footerPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = Math.Max(56, btnOk.Height + 20),
            Padding = new Padding(16, 10, 16, 10),
            BackColor = ThemeColors.StatusBarLight
        };
        footerPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Border);
            e.Graphics.DrawLine(pen, 0, 0, footerPanel.Width, 0);
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        buttons.Controls.AddRange([btnOk, btnCancel]);
        footerPanel.Controls.Add(buttons);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
        Controls.Add(root);
        Controls.Add(footerPanel);
        root.BringToFront();
    }

    private void TogglePatientMode()
    {
        bool existing = _radExisting.Checked && _patients.Count > 0;
        _cboPatient.Enabled = existing;
        foreach (Control c in new Control[] { _txtFullName, _dtDob, _cboGender, _txtPhone, _txtNationalId, _txtAddress, _txtAllergies })
        {
            c.Enabled = !existing;
        }
    }

    private void ApplyAgePrioritySuggestion()
    {
        DateOnly? dob = null;
        if (_radExisting.Checked && _patients.Count > 0 && _cboPatient.SelectedIndex >= 0 && _cboPatient.SelectedIndex < _patients.Count)
        {
            dob = _patients[_cboPatient.SelectedIndex].BirthDate;
        }
        else if (_radNew.Checked)
        {
            dob = DateOnly.FromDateTime(_dtDob.Value.Date);
        }

        if (!dob.HasValue)
        {
            _lblAgeSuggestion.Visible = false;
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = QueuePriorityRules.CalculateAge(dob.Value, today);
        var suggested = QueuePriorityRules.SuggestByAge(dob.Value, today);

        if (suggested.Level > 0)
        {
            _lblAgeSuggestion.Text = age < 6
                ? $"Gợi ý ưu tiên theo Luật KBCB 2023: Bệnh nhân {age} tuổi (< 6 tuổi) → tự chọn Mức 2 ({suggested.Reason})."
                : $"Gợi ý ưu tiên theo Luật KBCB 2023: Bệnh nhân {age} tuổi (≥ 75 tuổi) → tự chọn Mức 1 (có thể nâng Mức 2 nếu suy yếu).";
            _lblAgeSuggestion.Visible = true;

            for (int i = 0; i < QueuePriorityRules.Options.Count; i++)
            {
                if (QueuePriorityRules.Options[i].Category == suggested.Category)
                {
                    _cboPriority.SelectedIndex = i;
                    break;
                }
            }
        }
        else
        {
            _lblAgeSuggestion.Visible = false;
        }
    }

    private void OnSubmit(object? sender, EventArgs e)
    {
        if (_schedules.Count == 0 || _cboSchedule.SelectedIndex < 0)
        {
            MessageBox.Show(this, "Hiện không có ca bác sĩ nào đang tiếp nhận trong khoa.", "Không có ca khám",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int scheduleId = _schedules[_cboSchedule.SelectedIndex].Id;
        var selectedOpt = _cboPriority.SelectedIndex >= 0 && _cboPriority.SelectedIndex < QueuePriorityRules.Options.Count
            ? QueuePriorityRules.Options[_cboPriority.SelectedIndex]
            : QueuePriorityRules.Options[0];

        if (_radExisting.Checked && _patients.Count > 0 && _cboPatient.SelectedIndex >= 0)
        {
            ResultRequest = new WalkInReceptionRequest
            {
                PatientId = _patients[_cboPatient.SelectedIndex].Id,
                ScheduleId = scheduleId,
                Reason = NullIfEmpty(_txtReason.Text),
                PriorityLevel = selectedOpt.Level,
                PriorityReason = selectedOpt.DefaultReason,
                IdentityVerified = _chkVerified.Checked
            };
        }
        else
        {
            if (string.IsNullOrWhiteSpace(_txtFullName.Text) || string.IsNullOrWhiteSpace(_txtPhone.Text))
            {
                MessageBox.Show(this, "Vui lòng nhập đầy đủ Họ tên và Số điện thoại bệnh nhân.", "Thiếu thông tin",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ResultRequest = new WalkInReceptionRequest
            {
                FullName = _txtFullName.Text.Trim(),
                DateOfBirth = DateOnly.FromDateTime(_dtDob.Value.Date),
                Gender = _cboGender.SelectedIndex switch
                {
                    1 => Gender.Female,
                    2 => Gender.Other,
                    _ => Gender.Male
                },
                PhoneNumber = _txtPhone.Text.Trim(),
                NationalId = NullIfEmpty(_txtNationalId.Text),
                Address = NullIfEmpty(_txtAddress.Text),
                Allergies = NullIfEmpty(_txtAllergies.Text),
                ScheduleId = scheduleId,
                Reason = NullIfEmpty(_txtReason.Text),
                PriorityLevel = selectedOpt.Level,
                PriorityReason = selectedOpt.DefaultReason,
                IdentityVerified = _chkVerified.Checked
            };
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void AddCell(TableLayoutPanel panel, int row, int col, string label, Control input)
    {
        var box = new Panel { Dock = DockStyle.Fill, Height = 62, Padding = new Padding(2, 2, col == 0 ? 14 : 2, 4), BackColor = ThemeColors.PanelBackground };
        var lbl = new Label { Text = label, AutoSize = true, Font = UiHelper.BodyBoldFont, ForeColor = ThemeColors.DarkBlue, Location = new Point(2, 0) };
        UiHelper.StyleInputControl(input);
        input.Location = new Point(2, 24);
        input.Width = 260;
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        box.Controls.AddRange([lbl, input]);
        UiHelper.AttachInputBorders(box);
        panel.Controls.Add(box, col, row);
    }

    private static void AddFullRow(TableLayoutPanel panel, int row, string label, Control input)
    {
        var box = new Panel { Dock = DockStyle.Fill, Height = 62, Padding = new Padding(2, 2, 2, 4), BackColor = ThemeColors.PanelBackground };
        var lbl = new Label { Text = label, AutoSize = true, Font = UiHelper.BodyBoldFont, ForeColor = ThemeColors.DarkBlue, Location = new Point(2, 0) };
        UiHelper.StyleInputControl(input);
        input.Location = new Point(2, 24);
        input.Width = 580;
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        box.Controls.AddRange([lbl, input]);
        UiHelper.AttachInputBorders(box);
        panel.Controls.Add(box, 0, row);
        panel.SetColumnSpan(box, 2);
    }
}
