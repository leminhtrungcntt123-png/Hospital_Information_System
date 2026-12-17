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
    private readonly TextBox _txtReason = new();
    private readonly CheckBox _chkVerified = new();

    public WalkInReceptionRequest? ResultRequest { get; private set; }

    public WalkInReceptionDialog(
        IReadOnlyList<ReceptionSchedule> schedules,
        IReadOnlyList<ReceptionPatient> matchedPatients)
    {
        _schedules = schedules;
        _patients = matchedPatients;

        Text = "Đăng ký khám trực tiếp (Walk-in)";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        Size = new Size(560, 610);
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        BuildLayout();
        TogglePatientMode();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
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
        _radExisting.CheckedChanged += (_, _) => TogglePatientMode();

        _radNew.Text = "Tạo hồ sơ bệnh nhân mới";
        _radNew.AutoSize = true;
        _radNew.Checked = _patients.Count == 0;
        _radNew.Margin = new Padding(16, 0, 0, 0);
        _radNew.CheckedChanged += (_, _) => TogglePatientMode();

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
        AddFullRow(root, 1, "Hồ sơ bệnh nhân", _cboPatient);

        // New patient fields
        _dtDob.Format = DateTimePickerFormat.Custom;
        _dtDob.CustomFormat = "dd/MM/yyyy";
        _dtDob.Value = DateTime.Today.AddYears(-25);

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
        _cboPriority.Items.AddRange(["0 - Bình thường", "1 - Ưu tiên (Cao tuổi / Trẻ em)", "2 - Ưu tiên cao (Thai phụ / Khuyết tật)", "3 - Cấp cứu"]);
        _cboPriority.SelectedIndex = 0;
        AddCell(root, 7, 0, "Mức ưu tiên", _cboPriority);
        AddCell(root, 7, 1, "Lý do khám", _txtReason);

        _chkVerified.Text = "Đã đối chiếu giấy tờ tùy thân (CCCD / BHYT)";
        _chkVerified.AutoSize = true;
        _chkVerified.Checked = true;
        _chkVerified.Margin = new Padding(0, 8, 0, 8);
        root.Controls.Add(_chkVerified, 0, 8);
        root.SetColumnSpan(_chkVerified, 2);

        // Action buttons
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Margin = new Padding(0, 10, 0, 0)
        };

        var btnOk = new Button
        {
            Text = "Đăng ký & Cấp STT",
            Size = new Size(150, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Blue,
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        btnOk.FlatAppearance.BorderSize = 0;
        btnOk.Click += OnSubmit;

        var btnCancel = new Button
        {
            Text = "Hủy",
            Size = new Size(84, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            DialogResult = DialogResult.Cancel,
            Cursor = Cursors.Hand
        };
        btnCancel.FlatAppearance.BorderColor = Theme.LineDark;

        buttons.Controls.AddRange([btnOk, btnCancel]);
        root.Controls.Add(buttons, 0, 9);
        root.SetColumnSpan(buttons, 2);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
        Controls.Add(root);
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

    private void OnSubmit(object? sender, EventArgs e)
    {
        if (_schedules.Count == 0 || _cboSchedule.SelectedIndex < 0)
        {
            MessageBox.Show(this, "Hiện không có ca bác sĩ nào đang tiếp nhận trong khoa.", "Không có ca khám",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int scheduleId = _schedules[_cboSchedule.SelectedIndex].Id;

        if (_radExisting.Checked && _patients.Count > 0 && _cboPatient.SelectedIndex >= 0)
        {
            ResultRequest = new WalkInReceptionRequest
            {
                PatientId = _patients[_cboPatient.SelectedIndex].Id,
                ScheduleId = scheduleId,
                Reason = NullIfEmpty(_txtReason.Text),
                PriorityLevel = _cboPriority.SelectedIndex,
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
                PriorityLevel = _cboPriority.SelectedIndex,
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
        var box = new Panel { Dock = DockStyle.Fill, Height = 54, Padding = new Padding(0, 0, col == 0 ? 10 : 0, 4) };
        var lbl = new Label { Text = label, AutoSize = true, ForeColor = Theme.Text, Location = new Point(0, 0) };
        input.Location = new Point(0, 21);
        input.Width = 230;
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        box.Controls.AddRange([lbl, input]);
        panel.Controls.Add(box, col, row);
    }

    private static void AddFullRow(TableLayoutPanel panel, int row, string label, Control input)
    {
        var box = new Panel { Dock = DockStyle.Fill, Height = 54, Padding = new Padding(0, 0, 0, 4) };
        var lbl = new Label { Text = label, AutoSize = true, ForeColor = Theme.Text, Location = new Point(0, 0) };
        input.Location = new Point(0, 21);
        input.Width = 490;
        input.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        box.Controls.AddRange([lbl, input]);
        panel.Controls.Add(box, 0, row);
        panel.SetColumnSpan(box, 2);
    }
}
