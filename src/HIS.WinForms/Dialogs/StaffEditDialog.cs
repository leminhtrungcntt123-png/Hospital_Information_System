using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Dialogs;

public sealed class StaffEditDialog : Form
{
    private readonly TextBox _txtUsername;
    private readonly TextBox _txtPassword;
    private readonly TextBox _txtFullName;
    private readonly TextBox _txtEmail;
    private readonly TextBox _txtPhone;
    private readonly ComboBox _cboRole;
    private readonly ComboBox _cboDepartment;
    private readonly CheckBox _chkActive;
    private readonly bool _isEdit;

    public string StaffUsername => _txtUsername.Text.Trim();
    public string StaffPassword => _txtPassword.Text;
    public string StaffFullName => _txtFullName.Text.Trim();
    public string? StaffEmail => string.IsNullOrWhiteSpace(_txtEmail.Text) ? null : _txtEmail.Text.Trim();
    public string? StaffPhone => string.IsNullOrWhiteSpace(_txtPhone.Text) ? null : _txtPhone.Text.Trim();
    public int SelectedRoleId => _cboRole.SelectedItem is AdminRoleOption r ? r.Id : 0;
    public int? SelectedDepartmentId => _cboDepartment.Enabled && _cboDepartment.SelectedItem is DepartmentListItemDto d && d.Id > 0 ? d.Id : null;
    public bool IsStaffActive => _chkActive.Checked;

    public StaffEditDialog(
        IReadOnlyList<AdminRoleOption> roles,
        IReadOnlyList<DepartmentListItemDto> departments,
        AdminAccountRow? existing = null)
    {
        _isEdit = existing != null;
        Text = _isEdit ? $"Cập nhật tài khoản: {existing!.Username}" : "Tạo tài khoản nhân sự mới";
        Size = new Size(490, _isEdit ? 360 : 510);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        void AddLabel(string text)
        {
            Controls.Add(new Label
            {
                Text = text,
                Location = new Point(24, y),
                AutoSize = true,
                ForeColor = Theme.Navy,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            });
            y += 22;
        }

        AddLabel("Tên đăng nhập *");
        _txtUsername = new TextBox
        {
            Location = new Point(24, y),
            Size = new Size(424, 27),
            Text = existing?.Username ?? "",
            ReadOnly = _isEdit
        };
        Controls.Add(_txtUsername);
        y += 36;

        AddLabel(_isEdit ? "Mật khẩu mới (để trống nếu giữ nguyên)" : "Mật khẩu * (tối thiểu 8 ký tự)");
        _txtPassword = new TextBox
        {
            Location = new Point(24, y),
            Size = new Size(424, 27),
            UseSystemPasswordChar = true
        };
        Controls.Add(_txtPassword);
        y += 36;

        AddLabel("Họ và tên *");
        _txtFullName = new TextBox
        {
            Location = new Point(24, y),
            Size = new Size(424, 27),
            Text = existing?.Name ?? ""
        };
        Controls.Add(_txtFullName);
        y += 36;

        AddLabel("Vai trò hệ thống *");
        _cboRole = new ComboBox
        {
            Location = new Point(24, y),
            Size = new Size(424, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "Name",
            ValueMember = "Id",
            DataSource = roles.ToList()
        };
        if (existing != null)
        {
            var match = roles.FirstOrDefault(r => string.Equals(r.Code, existing.Role, StringComparison.OrdinalIgnoreCase));
            if (match != null) _cboRole.SelectedItem = match;
        }
        Controls.Add(_cboRole);
        y += 38;

        AddLabel("Khoa / Phòng phụ trách (bắt buộc với Bác sĩ, Trưởng khoa, Điều dưỡng)");
        var deptOptions = new List<DepartmentListItemDto> { new(0, "-- Không gắn khoa --", "") };
        deptOptions.AddRange(departments);
        _cboDepartment = new ComboBox
        {
            Location = new Point(24, y),
            Size = new Size(424, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "Name",
            ValueMember = "Id",
            DataSource = deptOptions,
            Enabled = !_isEdit
        };
        Controls.Add(_cboDepartment);
        y += 38;

        _txtEmail = new TextBox { Location = new Point(24, y + 22), Size = new Size(205, 27), Visible = !_isEdit };
        _txtPhone = new TextBox { Location = new Point(243, y + 22), Size = new Size(205, 27), Visible = !_isEdit };
        if (!_isEdit)
        {
            Controls.Add(new Label { Text = "Email", Location = new Point(24, y), AutoSize = true, ForeColor = Theme.Navy, Font = new Font("Segoe UI", 9F, FontStyle.Bold) });
            Controls.Add(new Label { Text = "Số điện thoại", Location = new Point(243, y), AutoSize = true, ForeColor = Theme.Navy, Font = new Font("Segoe UI", 9F, FontStyle.Bold) });
            Controls.Add(_txtEmail);
            Controls.Add(_txtPhone);
            y += 60;
        }

        _chkActive = new CheckBox
        {
            Text = "Tài khoản đang hoạt động",
            Location = new Point(24, y),
            AutoSize = true,
            Checked = existing?.IsActive ?? true,
            Visible = _isEdit
        };
        Controls.Add(_chkActive);

        _cboRole.SelectedIndexChanged += (_, _) => UpdateDepartmentState();
        UpdateDepartmentState();

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Lưu", Theme.Blue, Color.White, 96, 34);
        btnSave.Location = new Point(256, 11);
        btnSave.Click += OnSaveClick;

        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 96, 34);
        btnCancel.Location = new Point(360, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

        footer.Controls.Add(btnSave);
        footer.Controls.Add(btnCancel);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }

    private void UpdateDepartmentState()
    {
        if (_isEdit)
        {
            _cboDepartment.Enabled = false;
            return;
        }

        if (_cboRole.SelectedItem is AdminRoleOption role)
        {
            _cboDepartment.Enabled = role.RequiresDepartment;
        }
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        if (!_isEdit && string.IsNullOrWhiteSpace(StaffUsername))
        {
            MessageBox.Show(this, "Vui lòng nhập tên đăng nhập.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!_isEdit && StaffPassword.Length < 8)
        {
            MessageBox.Show(this, "Mật khẩu phải từ 8 ký tự trở lên.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(StaffFullName))
        {
            MessageBox.Show(this, "Vui lòng nhập họ và tên.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!_isEdit && _cboRole.SelectedItem is AdminRoleOption role && role.RequiresDepartment && !SelectedDepartmentId.HasValue)
        {
            MessageBox.Show(this, "Vai trò này bắt buộc phải chọn Khoa / Phòng phụ trách.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        DialogResult = DialogResult.OK;
    }
}
