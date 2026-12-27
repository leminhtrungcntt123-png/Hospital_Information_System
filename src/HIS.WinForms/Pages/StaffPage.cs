using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms.Pages;

public partial class StaffPage : UserControl
{
    private readonly IStaffService _staffService = null!;
    private readonly IDepartmentService? _departmentService;
    private readonly int _actorId;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private ComboBox _cmbRole = null!;
    private ComboBox _cmbStatus = null!;
    private TextBox _txtEditUsername = null!;
    private TextBox _txtEditPassword = null!;
    private TextBox _txtEditFullName = null!;
    private ComboBox _cmbEditRole = null!;
    private ComboBox _cmbEditDepartment = null!;
    private TextBox _txtEditSpecialty = null!;
    private TextBox _txtEditLicense = null!;
    private CheckBox _chkEditActive = null!;
    private IReadOnlyList<StaffListItemDto> _allStaff = Array.Empty<StaffListItemDto>();
    private IReadOnlyList<DepartmentListItemDto> _departments = Array.Empty<DepartmentListItemDto>();
    private bool _suppressFilter;
    private bool _isLoading;

    public StaffPage() : this(null!, null, 0) { }

    public StaffPage(IStaffService staffService) : this(staffService, null, 0) { }

    public StaffPage(IStaffService staffService, IDepartmentService? departmentService, int actorId = 0)
    {
        _staffService = staffService;
        _departmentService = departmentService;
        _actorId = actorId;
        BuildClassicLayout();
        Load += StaffPage_Load;
    }

    private void BuildClassicLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Nhân sự & Tài khoản",
            "Danh sách tài khoản nhân viên và vai trò tương ứng trong hệ thống.");
        _shell.SetSectionTitles("Bảng điều khiển", "Tìm kiếm & Bộ lọc", "Danh sách tài khoản nhân sự");

        _txtSearch = new TextBox
        {
            Width = 240,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên đăng nhập, họ tên..."
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();

        _cmbRole = new ComboBox { Width = 175, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4), Font = UiHelper.BodyFont };
        _cmbRole.SelectedIndexChanged += (_, _) => { if (!_suppressFilter) ApplyFilter(); };

        _cmbStatus = new ComboBox { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4), Font = UiHelper.BodyFont };
        _cmbStatus.Items.AddRange(new object[] { "Tất cả", "Hoạt động", "Vô hiệu hóa" });
        _cmbStatus.SelectedIndex = 0;
        _cmbStatus.SelectedIndexChanged += (_, _) => { if (!_suppressFilter) ApplyFilter(); };

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Vai trò:"));
        _shell.FilterPanel.Controls.Add(_cmbRole);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        _shell.FilterPanel.Controls.Add(_cmbStatus);

        _addButton = ClassicPageShell.CreateClassicButton("Thêm", 95, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        _editButton = ClassicPageShell.CreateClassicButton("Sửa", 95, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        _deleteButton = ClassicPageShell.CreateClassicButton("Xóa", 95, ClassicButtonVariant.Danger, AppIcons.Act_Delete);
        _refreshButton = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Default, AppIcons.Act_Refresh);
        var exportButton = ClassicPageShell.CreateClassicButton("Xuất Excel", 130, ClassicButtonVariant.Success, AppIcons.Act_Export);

        _addButton.Click += AddButton_Click;
        _editButton.Click += EditButton_Click;
        _deleteButton.Click += DeleteButton_Click;
        _refreshButton.Click += RefreshButton_Click;
        exportButton.Click += (_, _) => UiHelper.ExportGridToCsv(_staffGrid, "nhan-su", this);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { _addButton, _editButton, _deleteButton, _refreshButton, exportButton });

        _staffGrid = _shell.Grid;
        DataGridViewHelper.ConfigureGrid(_staffGrid);
        _staffGrid.AutoGenerateColumns = false;
        _staffGrid.Columns.AddRange(new DataGridViewColumn[]
        {
            new DataGridViewTextBoxColumn { Name = "colId", DataPropertyName = "Id", HeaderText = "Mã TK", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colUsername", DataPropertyName = "Username", HeaderText = "Tên đăng nhập", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colFullName", DataPropertyName = "FullName", HeaderText = "Họ và tên", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colRoleName", DataPropertyName = "RoleName", HeaderText = "Vai trò", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colDepartment", DataPropertyName = "DepartmentName", HeaderText = "Khoa", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colRoleCode", DataPropertyName = "RoleCode", HeaderText = "Mã vai trò", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colStatusText", DataPropertyName = "IsActive", HeaderText = "Trạng thái", ReadOnly = true }
        });
        DataGridViewHelper.SetColumnSpecs(_staffGrid,
            new GridColumnSpec("colId", 7, 68, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("colUsername", 15, 130, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("colFullName", 22, 170, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("colRoleName", 15, 130, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("colDepartment", 18, 150, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("colRoleCode", 12, 115, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("colStatusText", 14, 125, DataGridViewContentAlignment.MiddleCenter));

        _staffGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var colName = _staffGrid.Columns[e.ColumnIndex].Name;
            if (colName == "colDepartment" && (e.Value == null || string.IsNullOrWhiteSpace(e.Value.ToString())))
            {
                e.Value = "-";
                e.FormattingApplied = true;
            }
            else if (colName == "colStatusText" && e.RowIndex < _staffGrid.Rows.Count && _staffGrid.Rows[e.RowIndex].DataBoundItem is StaffListItemDto item)
            {
                var now = DateTime.Now;
                if (!item.IsActive)
                {
                    e.Value = "Vô hiệu hóa";
                    e.CellStyle!.ForeColor = Theme.Red;
                }
                else if (item.LockedUntil.HasValue && item.LockedUntil.Value > now)
                {
                    e.Value = $"Khóa tạm ({item.LockedUntil.Value:HH:mm})";
                    e.CellStyle!.ForeColor = Color.DarkOrange;
                }
                else
                {
                    e.Value = "Hoạt động";
                    e.CellStyle!.ForeColor = Theme.Green;
                }
                e.FormattingApplied = true;
            }
        };

        _statusLabel = _shell.ConnectionStatusLabel;

        _txtEditUsername = new TextBox { PlaceholderText = "Nhập tên đăng nhập..." };
        _txtEditPassword = new TextBox { UseSystemPasswordChar = true, PlaceholderText = "Bắt buộc khi thêm; để trống khi sửa" };
        _txtEditFullName = new TextBox { PlaceholderText = "Nhập họ và tên..." };
        _cmbEditRole = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbEditRole.SelectedIndexChanged += (_, _) => UpdateDynamicRoleFields();
        _cmbEditDepartment = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _txtEditSpecialty = new TextBox { PlaceholderText = "Chuyên môn (bác sĩ)..." };
        _txtEditLicense = new TextBox { PlaceholderText = "Số CCHN (bác sĩ)..." };
        _chkEditActive = new CheckBox { Text = "Đang hoạt động", Checked = true };

        _shell.SetInlineEditor("Thông tin tài khoản nhân sự", ClassicPageShell.CreateInlineEditorGrid(
            ("Tên đăng nhập:", _txtEditUsername),
            ("Mật khẩu:", _txtEditPassword),
            ("Họ và tên:", _txtEditFullName),
            ("Vai trò:", _cmbEditRole),
            ("Khoa chuyên môn:", _cmbEditDepartment),
            ("Chuyên môn:", _txtEditSpecialty),
            ("Số CCHN:", _txtEditLicense),
            ("Trạng thái:", _chkEditActive)));

        _staffGrid.SelectionChanged += (_, _) => PopulateEditorFromSelection();
        _staffGrid.CellClick += (_, _) => PopulateEditorFromSelection();
        Controls.Add(_shell);
    }

    private string? GetSelectedEditRoleCode() =>
        (_cmbEditRole.SelectedItem as RoleOptionDto)?.Code;

    private void UpdateDynamicRoleFields()
    {
        var roleCode = GetSelectedEditRoleCode();
        bool needsDept = roleCode is "DOCTOR" or "NURSE" or "DEPARTMENT_HEAD";
        bool isDoctor = roleCode == "DOCTOR";

        _cmbEditDepartment.Enabled = needsDept;
        if (!needsDept && _cmbEditDepartment.Items.Count > 0)
        {
            _cmbEditDepartment.SelectedIndex = 0;
        }

        _txtEditSpecialty.Enabled = isDoctor;
        _txtEditLicense.Enabled = isDoctor;
        if (!isDoctor)
        {
            _txtEditSpecialty.Clear();
            _txtEditLicense.Clear();
        }
    }

    private int? GetSelectedDepartmentId()
    {
        if (!_cmbEditDepartment.Enabled) return null;
        if (_cmbEditDepartment.SelectedValue is int deptId && deptId > 0) return deptId;
        return null;
    }

    private async void StaffPage_Load(object? sender, EventArgs e)
    {
        if (!DesignMode && _staffService != null)
        {
            await LoadStaffAsync();
        }
    }

    private async void AddButton_Click(object? sender, EventArgs e) => await OnAddStaffAsync();
    private async void EditButton_Click(object? sender, EventArgs e) => await OnEditStaffAsync();
    private async void DeleteButton_Click(object? sender, EventArgs e) => await OnDeleteStaffAsync();
    private async void RefreshButton_Click(object? sender, EventArgs e)
    {
        ClearEditor();
        await LoadStaffAsync();
    }

    private void PopulateEditorFromSelection()
    {
        if (_shell.IsSelectionSuppressed || _staffGrid.SelectedRows.Count == 0) return;
        var s = GetSelectedStaff();
        if (s == null) return;
        _txtEditUsername.Text = s.Username;
        _txtEditPassword.Text = string.Empty;
        _txtEditFullName.Text = s.FullName;
        if (_cmbEditRole.DataSource is IEnumerable<RoleOptionDto> roles)
        {
            var matchRole = roles.FirstOrDefault(r => r.Code == s.RoleCode);
            if (matchRole != null) _cmbEditRole.SelectedValue = matchRole.Id;
        }
        UpdateDynamicRoleFields();
        if (s.DepartmentId.HasValue && _cmbEditDepartment.Enabled)
        {
            _cmbEditDepartment.SelectedValue = s.DepartmentId.Value;
        }
        else if (_cmbEditDepartment.Items.Count > 0)
        {
            _cmbEditDepartment.SelectedIndex = 0;
        }
        _txtEditSpecialty.Text = s.Specialty ?? string.Empty;
        _txtEditLicense.Text = s.LicenseNumber ?? string.Empty;
        _chkEditActive.Checked = s.IsActive;
    }

    private void ClearEditor()
    {
        _txtEditUsername.Clear();
        _txtEditPassword.Clear();
        _txtEditFullName.Clear();
        if (_cmbEditRole.Items.Count > 0) _cmbEditRole.SelectedIndex = 0;
        if (_cmbEditDepartment.Items.Count > 0) _cmbEditDepartment.SelectedIndex = 0;
        _txtEditSpecialty.Clear();
        _txtEditLicense.Clear();
        _chkEditActive.Checked = true;
        UpdateDynamicRoleFields();
    }

    private StaffListItemDto? GetSelectedStaff() =>
        ClassicPageShell.GetSelectedRow<StaffListItemDto>(_staffGrid);

    private async Task OnAddStaffAsync()
    {
        var username = _txtEditUsername.Text.Trim();
        var password = _txtEditPassword.Text;
        var fullName = _txtEditFullName.Text.Trim();
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fullName))
        {
            MessageBox.Show(this, "Vui lòng nhập Tên đăng nhập, Mật khẩu và Họ tên.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditUsername.Focus();
            return;
        }
        if (_cmbEditRole.SelectedValue is not int roleId || roleId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn vai trò.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var roleCode = GetSelectedEditRoleCode();
        var deptId = GetSelectedDepartmentId();
        if (roleCode is "DOCTOR" or "NURSE" or "DEPARTMENT_HEAD" && !deptId.HasValue)
        {
            MessageBox.Show(this, "Vui lòng chọn Khoa chuyên môn cho vai trò này.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _cmbEditDepartment.Focus();
            return;
        }

        try
        {
            await _staffService.CreateStaffAsync(
                username,
                password,
                fullName,
                roleId,
                _chkEditActive.Checked,
                deptId,
                _txtEditSpecialty.Enabled ? _txtEditSpecialty.Text.Trim() : null,
                _txtEditLicense.Enabled ? _txtEditLicense.Text.Trim() : null,
                _actorId > 0 ? _actorId : null);
            _statusLabel.Text = $"Đã thêm tài khoản '{username}' thành công.";
            _statusLabel.ForeColor = Theme.Green;
            ClearEditor();
            await LoadStaffAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi thêm nhân sự", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnEditStaffAsync()
    {
        var selected = GetSelectedStaff();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn một tài khoản để sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var fullName = _txtEditFullName.Text.Trim();
        if (string.IsNullOrWhiteSpace(fullName) || _cmbEditRole.SelectedValue is not int roleId || roleId <= 0)
        {
            MessageBox.Show(this, "Vui lòng nhập Họ và tên và chọn Vai trò hợp lệ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var roleCode = GetSelectedEditRoleCode();
        var deptId = GetSelectedDepartmentId();
        if (roleCode is "DOCTOR" or "NURSE" or "DEPARTMENT_HEAD" && !deptId.HasValue)
        {
            MessageBox.Show(this, "Vui lòng chọn Khoa chuyên môn cho vai trò này.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _cmbEditDepartment.Focus();
            return;
        }

        try
        {
            await _staffService.UpdateStaffAsync(
                selected.Id,
                _txtEditPassword.Text,
                fullName,
                roleId,
                _chkEditActive.Checked,
                deptId,
                _txtEditSpecialty.Enabled ? _txtEditSpecialty.Text.Trim() : null,
                _txtEditLicense.Enabled ? _txtEditLicense.Text.Trim() : null,
                _actorId > 0 ? _actorId : null);
            _statusLabel.Text = $"Đã cập nhật tài khoản '{selected.Username}' thành công.";
            _statusLabel.ForeColor = Theme.Green;
            _txtEditPassword.Clear();
            await LoadStaffAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnDeleteStaffAsync()
    {
        var selected = GetSelectedStaff();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn một tài khoản để xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Bạn có chắc chắn muốn vô hiệu hóa tài khoản '{selected.Username}' ({selected.FullName}) không?",
            "Xác nhận vô hiệu hóa",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            try
            {
                await _staffService.DeleteStaffAsync(selected.Id, _actorId > 0 ? _actorId : null);
                _statusLabel.Text = $"Đã vô hiệu hóa tài khoản '{selected.Username}' thành công.";
                _statusLabel.ForeColor = Theme.Green;
                await LoadStaffAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Không thể vô hiệu hóa nhân sự", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private async Task LoadStaffAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        SetButtonsEnabled(false);
        Cursor = Cursors.WaitCursor;
        _statusLabel.ForeColor = ThemeColors.MutedText;
        _statusLabel.Text = "Đang tải dữ liệu...";

        try
        {
            _allStaff = await _staffService.GetStaffAsync();
            var roles = await _staffService.GetRolesAsync();
            if (_departmentService != null)
            {
                _departments = await _departmentService.GetDepartmentsAsync();
            }
            if (IsDisposed || Disposing) return;

            _cmbEditRole.DisplayMember = nameof(RoleOptionDto.Name);
            _cmbEditRole.ValueMember = nameof(RoleOptionDto.Id);
            _cmbEditRole.DataSource = roles.ToList();

            var deptOptions = new List<DepartmentListItemDto>
            {
                new DepartmentListItemDto(0, "-- Chọn khoa --", string.Empty)
            };
            deptOptions.AddRange(_departments.OrderBy(d => d.Name));
            _cmbEditDepartment.DisplayMember = nameof(DepartmentListItemDto.Name);
            _cmbEditDepartment.ValueMember = nameof(DepartmentListItemDto.Id);
            _cmbEditDepartment.DataSource = deptOptions;

            _suppressFilter = true;
            var prevRole = _cmbRole.SelectedItem?.ToString();
            _cmbRole.Items.Clear();
            _cmbRole.Items.Add("-- Tất cả vai trò --");
            foreach (var r in _allStaff.Select(s => s.RoleName).Where(r => !string.IsNullOrWhiteSpace(r)).Distinct().OrderBy(r => r))
            {
                _cmbRole.Items.Add(r);
            }
            _cmbRole.SelectedIndex = prevRole != null && _cmbRole.Items.Contains(prevRole) ? _cmbRole.Items.IndexOf(prevRole) : 0;
            _suppressFilter = false;
            _shell.BindWithoutSelection(ApplyFilter, ClearEditor);
            _statusLabel.Text = $"Đã tải {_allStaff.Count} tài khoản lúc {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            if (IsDisposed || Disposing) return;
            _suppressFilter = false;
            _statusLabel.Text = $"Lỗi tải danh sách nhân sự: {ex.Message}";
            _statusLabel.ForeColor = Theme.Red;

            MessageBox.Show(
                this,
                $"Không thể tải danh sách nhân sự từ cơ sở dữ liệu.\n\nChi tiết: {ex.Message}",
                "Lỗi kết nối dữ liệu",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            _isLoading = false;
            if (!IsDisposed && !Disposing)
            {
                SetButtonsEnabled(true);
                Cursor = Cursors.Default;
            }
        }
    }

    private void ApplyFilter()
    {
        var kw = _txtSearch.Text.Trim();
        var role = _cmbRole.SelectedIndex > 0 ? _cmbRole.SelectedItem?.ToString() : null;
        var statusIdx = _cmbStatus.SelectedIndex;

        var filtered = _allStaff.Where(s =>
            (string.IsNullOrEmpty(kw) ||
             s.Username.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
             s.FullName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
             s.RoleName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
             (s.DepartmentName != null && s.DepartmentName.Contains(kw, StringComparison.OrdinalIgnoreCase))) &&
            (role == null || string.Equals(s.RoleName, role, StringComparison.OrdinalIgnoreCase)) &&
            (statusIdx == 0 || (statusIdx == 1 && s.IsActive) || (statusIdx == 2 && !s.IsActive))
        ).ToList();

        _staffGrid.DataSource = filtered;
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} tài khoản";
    }

    private void SetButtonsEnabled(bool enabled)
    {
        _addButton.Enabled = enabled;
        _editButton.Enabled = enabled;
        _deleteButton.Enabled = enabled;
        _refreshButton.Enabled = enabled;
    }
}
