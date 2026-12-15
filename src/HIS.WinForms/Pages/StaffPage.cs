using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public sealed class StaffPage : UserControl
{
    private readonly IStaffService _staffService;
    private readonly IDepartmentService _departmentService;
    private readonly UserSession _session;

    private readonly DataGridView _grid;
    private readonly TextBox _txtSearch;
    private readonly ComboBox _cboRoleFilter;
    private readonly Label _lblStatus;
    private IReadOnlyList<AdminAccountRow> _accounts = [];

    public StaffPage(IStaffService staffService, IDepartmentService departmentService, UserSession session)
    {
        _staffService = staffService;
        _departmentService = departmentService;
        _session = session;

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 18, 24, 16);

        var header = UiHelpers.CreatePageHeader(
            "Quản lý nhân sự & tài khoản",
            "Tạo tài khoản Bác sĩ, Trưởng khoa, Điều dưỡng, Admin; gán khoa và khóa/mở khóa trạng thái hoạt động.");

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 6, 0, 6),
            WrapContents = false
        };

        _txtSearch = new TextBox
        {
            Width = 210,
            PlaceholderText = "Tìm tên, username, khoa...",
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(0, 3, 10, 0)
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();

        _cboRoleFilter = new ComboBox
        {
            Width = 170,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(0, 3, 12, 0)
        };
        _cboRoleFilter.Items.AddRange(["Tất cả vai trò", "ADMIN", "DEPARTMENT_HEAD", "DOCTOR", "NURSE", "PATIENT"]);
        _cboRoleFilter.SelectedIndex = 0;
        _cboRoleFilter.SelectedIndexChanged += (_, _) => ApplyFilter();

        var btnAdd = UiHelpers.CreateButton("+ Tạo tài khoản", Theme.Blue, Color.White, 140, 32);
        var btnEdit = UiHelpers.CreateButton("Sửa thông tin", Theme.Surface, Theme.Navy, 120, 32);
        var btnToggle = UiHelpers.CreateButton("Khóa / Mở khóa", Theme.Amber, Color.White, 130, 32);
        var btnDelete = UiHelpers.CreateButton("Xóa tài khoản", Theme.Red, Color.White, 120, 32);
        var btnRefresh = UiHelpers.CreateButton("Làm mới", Theme.Surface, Theme.Navy, 95, 32);

        btnAdd.Click += async (_, _) => await OnAddAsync();
        btnEdit.Click += async (_, _) => await OnEditAsync();
        btnToggle.Click += async (_, _) => await OnToggleActiveAsync();
        btnDelete.Click += async (_, _) => await OnDeleteAsync();
        btnRefresh.Click += async (_, _) => await LoadAsync();

        toolbar.Controls.AddRange([_txtSearch, _cboRoleFilter, btnAdd, btnEdit, btnToggle, btnDelete, btnRefresh]);

        _grid = UiHelpers.CreateGrid();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "ID", FillWeight = 25 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Username", HeaderText = "Tên đăng nhập", FillWeight = 65 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "FullName", HeaderText = "Họ và tên", FillWeight = 95 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "RoleName", HeaderText = "Vai trò", FillWeight = 65 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Department", HeaderText = "Khoa / Phòng", FillWeight = 75 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", FillWeight = 55 });

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Theme.Canvas };
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.Muted,
            Text = "Đang tải..."
        };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_grid);
        Controls.Add(statusPanel);
        Controls.Add(toolbar);
        Controls.Add(header);

        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            _accounts = await _staffService.GetAdminAccountsAsync(_session.AccountId);
            ApplyFilter();
            _lblStatus.Text = $"Tổng số {_accounts.Count} tài khoản trong hệ thống.";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải nhân sự: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private void ApplyFilter()
    {
        string q = _txtSearch.Text.Trim().ToLowerInvariant();
        string role = _cboRoleFilter.SelectedItem?.ToString() ?? "Tất cả vai trò";

        var filtered = _accounts.Where(a =>
            (role == "Tất cả vai trò" || string.Equals(a.Role, role, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(q)
             || a.Username.ToLowerInvariant().Contains(q)
             || a.Name.ToLowerInvariant().Contains(q)
             || (a.Department ?? "").ToLowerInvariant().Contains(q))).ToList();

        _grid.Rows.Clear();
        foreach (var acc in filtered)
        {
            int idx = _grid.Rows.Add(
                acc.Id,
                acc.Username,
                acc.Name,
                $"{acc.RoleName} ({acc.Role})",
                string.IsNullOrWhiteSpace(acc.Department) ? "—" : acc.Department,
                acc.IsActive ? "Hoạt động" : "Đã khóa");
            _grid.Rows[idx].Tag = acc;
            if (!acc.IsActive)
            {
                _grid.Rows[idx].DefaultCellStyle.ForeColor = Theme.Red;
            }
        }
    }

    private AdminAccountRow? GetSelected() => _grid.CurrentRow?.Tag as AdminAccountRow;

    private async Task OnAddAsync()
    {
        try
        {
            var roles = await _staffService.GetAdminRolesAsync(_session.AccountId);
            var depts = await _departmentService.GetDepartmentsAsync();
            using var dlg = new StaffEditDialog(roles, depts);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            await _staffService.CreateAdminAccountAsync(_session.AccountId, new CreateAdminAccountRequest
            {
                Username = dlg.StaffUsername,
                Password = dlg.StaffPassword,
                FullName = dlg.StaffFullName,
                Email = dlg.StaffEmail,
                PhoneNumber = dlg.StaffPhone,
                RoleId = dlg.SelectedRoleId,
                DepartmentId = dlg.SelectedDepartmentId
            });

            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể tạo tài khoản", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnEditAsync()
    {
        var selected = GetSelected();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn tài khoản cần sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            var roles = await _staffService.GetAdminRolesAsync(_session.AccountId);
            var depts = await _departmentService.GetDepartmentsAsync();
            using var dlg = new StaffEditDialog(roles, depts, selected);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            await _staffService.UpdateStaffAsync(
                selected.Id,
                string.IsNullOrWhiteSpace(dlg.StaffPassword) ? null : dlg.StaffPassword,
                dlg.StaffFullName,
                dlg.SelectedRoleId,
                dlg.IsStaffActive);

            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể cập nhật tài khoản", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnToggleActiveAsync()
    {
        var selected = GetSelected();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn tài khoản.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!selected.CanChangeStatus)
        {
            MessageBox.Show(this, "Không thể tự khóa tài khoản đang đăng nhập.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            await _staffService.SetAccountActiveAsync(_session.AccountId, selected.Id, !selected.IsActive);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi đổi trạng thái", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnDeleteAsync()
    {
        var selected = GetSelected();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn tài khoản cần xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (selected.Id == _session.AccountId)
        {
            MessageBox.Show(this, "Không thể xóa tài khoản đang đăng nhập.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (MessageBox.Show(this, $"Xóa tài khoản '{selected.Username}'?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            await _staffService.DeleteStaffAsync(selected.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể xóa tài khoản", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
