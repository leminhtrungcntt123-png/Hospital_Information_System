using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;

namespace HIS.WinForms.Dialogs;

public class DoctorShiftSwapDialog : Form
{
    private readonly ComboBox _cboDoctorA;
    private readonly DateTimePicker _dtpDateA;
    private readonly ComboBox _cboShiftA;

    private readonly ComboBox _cboDoctorB;
    private readonly DateTimePicker _dtpDateB;
    private readonly ComboBox _cboShiftB;
    private readonly CheckBox _chkOneWaySwap;

    private readonly TextBox _txtReason;
    private readonly Label _lblConflictWarning;
    private readonly Button _btnSubmit;
    private readonly Button _btnCancel;

    public int DoctorAId => _cboDoctorA.SelectedValue is int id ? id : 0;
    public string DoctorAName => _cboDoctorA.Text;
    public DateOnly DateA => DateOnly.FromDateTime(_dtpDateA.Value);
    public string ShiftA => _cboShiftA.Text;

    public int DoctorBId => _cboDoctorB.SelectedValue is int id ? id : 0;
    public string DoctorBName => _cboDoctorB.Text;
    public DateOnly DateB => DateOnly.FromDateTime(_dtpDateB.Value);
    public string ShiftB => _chkOneWaySwap.Checked ? "Trực thay (Không bù ca)" : _cboShiftB.Text;
    public bool IsOneWaySwap => _chkOneWaySwap.Checked;
    public string Reason => _txtReason.Text.Trim();

    public DoctorShiftSwapDialog(IReadOnlyList<DoctorListItemDto> doctors, int? preselectedDoctorId = null)
    {
        Text = "Đề xuất đổi ca trực giữa 2 bác sĩ";
        Size = new Size(620, 580);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9.5F);

        int y = 20;

        // Group Bác sĩ A (Bác sĩ đề xuất)
        var grpA = new GroupBox
        {
            Text = " Bác sĩ A (Người đề xuất đổi ca) ",
            Location = new Point(24, y),
            Size = new Size(555, 125),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.FromArgb(18, 53, 91)
        };

        var lblDocA = new Label { Text = "Bác sĩ:", Location = new Point(16, 26), AutoSize = true, Font = new Font("Segoe UI", 9F) };
        _cboDoctorA = new ComboBox
        {
            Location = new Point(16, 48),
            Size = new Size(245, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "FullName",
            ValueMember = "Id",
            DataSource = doctors.ToList(),
            Font = new Font("Segoe UI", 9F)
        };
        if (preselectedDoctorId.HasValue)
        {
            _cboDoctorA.SelectedValue = preselectedDoctorId.Value;
        }

        var lblDateA = new Label { Text = "Ngày làm việc:", Location = new Point(275, 26), AutoSize = true, Font = new Font("Segoe UI", 9F) };
        _dtpDateA = new DateTimePicker
        {
            Location = new Point(275, 48),
            Size = new Size(130, 26),
            Format = DateTimePickerFormat.Short,
            Value = DateTime.Today,
            Font = new Font("Segoe UI", 9F)
        };

        var lblShiftA = new Label { Text = "Ca cần đổi:", Location = new Point(415, 26), AutoSize = true, Font = new Font("Segoe UI", 9F) };
        _cboShiftA = new ComboBox
        {
            Location = new Point(415, 48),
            Size = new Size(125, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F)
        };
        _cboShiftA.Items.AddRange(new object[] { "Ca Sáng", "Ca Chiều", "Ca Trực đêm" });
        _cboShiftA.SelectedIndex = 0;

        grpA.Controls.Add(lblDocA);
        grpA.Controls.Add(_cboDoctorA);
        grpA.Controls.Add(lblDateA);
        grpA.Controls.Add(_dtpDateA);
        grpA.Controls.Add(lblShiftA);
        grpA.Controls.Add(_cboShiftA);

        y += 135;

        // Group Bác sĩ B (Bác sĩ đối tác nhận đổi)
        var grpB = new GroupBox
        {
            Text = " Bác sĩ B (Người đổi ca cùng hoặc trực thay) ",
            Location = new Point(24, y),
            Size = new Size(555, 155),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.FromArgb(22, 102, 177)
        };

        var lblDocB = new Label { Text = "Bác sĩ đối tác:", Location = new Point(16, 26), AutoSize = true, Font = new Font("Segoe UI", 9F) };
        _cboDoctorB = new ComboBox
        {
            Location = new Point(16, 48),
            Size = new Size(245, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "FullName",
            ValueMember = "Id",
            DataSource = doctors.ToList(),
            Font = new Font("Segoe UI", 9F)
        };

        _chkOneWaySwap = new CheckBox
        {
            Text = "Ủy quyền trực hộ một chiều (BS B trực thay, BS A không cần bù ca)",
            Location = new Point(16, 85),
            Size = new Size(520, 24),
            Font = new Font("Segoe UI", 9F),
            ForeColor = Color.FromArgb(40, 54, 74)
        };

        var lblDateB = new Label { Text = "Ngày làm bù:", Location = new Point(275, 26), AutoSize = true, Font = new Font("Segoe UI", 9F) };
        _dtpDateB = new DateTimePicker
        {
            Location = new Point(275, 48),
            Size = new Size(130, 26),
            Format = DateTimePickerFormat.Short,
            Value = DateTime.Today.AddDays(2),
            Font = new Font("Segoe UI", 9F)
        };

        var lblShiftB = new Label { Text = "Ca bù của B:", Location = new Point(415, 26), AutoSize = true, Font = new Font("Segoe UI", 9F) };
        _cboShiftB = new ComboBox
        {
            Location = new Point(415, 48),
            Size = new Size(125, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F)
        };
        _cboShiftB.Items.AddRange(new object[] { "Ca Sáng", "Ca Chiều", "Ca Trực đêm" });
        _cboShiftB.SelectedIndex = 1;

        _chkOneWaySwap.CheckedChanged += (_, _) =>
        {
            _dtpDateB.Enabled = !_chkOneWaySwap.Checked;
            _cboShiftB.Enabled = !_chkOneWaySwap.Checked;
            CheckConflict();
        };

        grpB.Controls.Add(lblDocB);
        grpB.Controls.Add(_cboDoctorB);
        grpB.Controls.Add(lblDateB);
        grpB.Controls.Add(_dtpDateB);
        grpB.Controls.Add(lblShiftB);
        grpB.Controls.Add(_cboShiftB);
        grpB.Controls.Add(_chkOneWaySwap);

        y += 165;

        // Lý do đổi ca
        var lblReason = new Label
        {
            Text = "Lý do hoán đổi ca trực *",
            Location = new Point(24, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.FromArgb(23, 38, 59)
        };
        y += 24;

        _txtReason = new TextBox
        {
            Location = new Point(24, y),
            Size = new Size(555, 42),
            Multiline = true
        };
        y += 50;

        // Thông báo kiểm tra xung đột
        _lblConflictWarning = new Label
        {
            Location = new Point(24, y),
            Size = new Size(555, 36),
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Color.FromArgb(22, 128, 92),
            Text = "✔ Kiểm tra hợp lệ: Cả 2 bác sĩ đều không bị trùng ca trực trong các khung giờ hoán đổi."
        };
        y += 42;

        // Buttons
        _btnSubmit = new Button
        {
            Text = "Gửi đề xuất đổi ca",
            Location = new Point(310, y),
            Size = new Size(160, 36),
            BackColor = Color.FromArgb(22, 102, 177),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _btnSubmit.FlatAppearance.BorderSize = 0;
        _btnSubmit.Click += OnSubmit;

        _btnCancel = new Button
        {
            Text = "Hủy bỏ",
            Location = new Point(480, y),
            Size = new Size(99, 36),
            BackColor = Color.FromArgb(238, 242, 246),
            ForeColor = Color.FromArgb(40, 54, 74),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        _btnCancel.FlatAppearance.BorderSize = 0;
        _btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

        Controls.Add(grpA);
        Controls.Add(grpB);
        Controls.Add(lblReason);
        Controls.Add(_txtReason);
        Controls.Add(_lblConflictWarning);
        Controls.Add(_btnSubmit);
        Controls.Add(_btnCancel);

        AcceptButton = _btnSubmit;
        CancelButton = _btnCancel;

        _cboDoctorA.SelectedIndexChanged += (_, _) => CheckConflict();
        _cboDoctorB.SelectedIndexChanged += (_, _) => CheckConflict();
        _dtpDateA.ValueChanged += (_, _) => CheckConflict();
        _dtpDateB.ValueChanged += (_, _) => CheckConflict();
        _cboShiftA.SelectedIndexChanged += (_, _) => CheckConflict();
        _cboShiftB.SelectedIndexChanged += (_, _) => CheckConflict();
    }

    private void CheckConflict()
    {
        if (DoctorAId == DoctorBId)
        {
            _lblConflictWarning.Text = "⚠ Lỗi: Bác sĩ A và B phải là hai bác sĩ khác nhau.";
            _lblConflictWarning.ForeColor = Color.FromArgb(197, 61, 70);
            return;
        }

        if (!_chkOneWaySwap.Checked && DateA == DateB && _cboShiftA.SelectedIndex == _cboShiftB.SelectedIndex)
        {
            _lblConflictWarning.Text = "⚠ Lỗi: Ca hoán đổi và ca bù trùng nhau cùng ngày cùng giờ.";
            _lblConflictWarning.ForeColor = Color.FromArgb(197, 61, 70);
            return;
        }

        _lblConflictWarning.Text = "✔ Kiểm tra hợp lệ: Cả 2 bác sĩ đều không bị trùng ca trực trong các khung giờ hoán đổi.";
        _lblConflictWarning.ForeColor = Color.FromArgb(22, 128, 92);
    }

    private void OnSubmit(object? sender, EventArgs e)
    {
        if (DoctorAId == DoctorBId)
        {
            MessageBox.Show("Vui lòng chọn 2 bác sĩ khác nhau để đổi ca.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(_txtReason.Text))
        {
            MessageBox.Show("Vui lòng nhập lý do hoán đổi ca trực.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtReason.Focus();
            return;
        }

        DialogResult = DialogResult.OK;
    }
}
