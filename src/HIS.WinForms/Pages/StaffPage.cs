using HIS.WinForms.Infrastructure;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms.Pages;

public partial class StaffPage : OperationPage
{
    private readonly IStaffService _staffService = null!;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private ComboBox _cmbRole = null!;
    private ComboBox _cmbStatus = null!;
    private TextBox _txtEditUsername = null!;
    private TextBox _txtEditPassword = null!;
    private TextBox _txtEditFullName = null!;
    private ComboBox _cmbEditRole = null!;
    private CheckBox _chkEditActive = null!;
    private IReadOnlyList<StaffListItemDto> _allStaff = Array.Empty<StaffListItemDto>();
    private bool _suppressFilter;
    private bool _isLoading;

    public StaffPage() : this(null!) { }

    public StaffPage(IStaffService staffService)
    {
        _staffService = staffService;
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
        _cmbStatus.Items.AddRange(new object[] { "Tất cả", "Hoạt động", "Đã khóa" });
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
        _staffGrid.AutoGenerateColumns = false;
        _staffGrid.Columns.AddRange(new DataGridViewColumn[]
        {
            new DataGridViewTextBoxColumn { Name = "colId", DataPropertyName = "Id", HeaderText = "Mã TK", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colUsername", DataPropertyName = "Username", HeaderText = "Tên đăng nhập", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colFullName", DataPropertyName = "FullName", HeaderText = "Họ và tên", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colRoleName", DataPropertyName = "RoleName", HeaderText = "Vai trò", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colRoleCode", DataPropertyName = "RoleCode", HeaderText = "Mã vai trò", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colStatusText", DataPropertyName = "IsActive", HeaderText = "Trạng thái", ReadOnly = true }
        });
        _staffGrid.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex >= 0 && _staffGrid.Columns[e.ColumnIndex].Name == "colStatusText" && e.Value is bool active)
            {
                e.Value = active ? "Hoạt động" : "Đã khóa";
                e.CellStyle!.ForeColor = active ? Theme.Green : Theme.Red;
                e.FormattingApplied = true;
            }
        };

        _statusLabel = _shell.ConnectionStatusLabel;

        _txtEditUsername = new TextBox { PlaceholderText = "Nhập tên đăng nhập..." };
        _txtEditPassword = new TextBox { UseSystemPasswordChar = true, PlaceholderText = "Bắt buộc khi thêm; để trống khi sửa để giữ cũ" };
        _txtEditFullName = new TextBox { PlaceholderText = "Nhập họ và tên..." };
        _cmbEditRole = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _chkEditActive = new CheckBox { Text = "Đang hoạt động", Checked = true };
        _shell.SetInlineEditor("Thông tin tài khoản nhân sự", ClassicPageShell.CreateInlineEditorGrid(
            ("Tên đăng nhập:", _txtEditUsername),
            ("Mật khẩu:", _txtEditPassword),
            ("Họ và tên:", _txtEditFullName),
            ("Vai trò:", _cmbEditRole),
            ("Trạng thái:", _chkEditActive)));

        _staffGrid.SelectionChanged += (_, _) => PopulateEditorFromSelection();
        Controls.Add(_shell);
    }

    private async void StaffPage_Load(object? sender, EventArgs e)
    {
        if (!DesignMode && _staffService != null)
        {
            await RunPageAsync(LoadStaffAsync, _statusLabel);
        }
    }

    private async void AddButton_Click(object? sender, EventArgs e) => await RunPageAsync(OnAddStaffAsync, _statusLabel);
    private async void EditButton_Click(object? sender, EventArgs e) => await RunPageAsync(OnEditStaffAsync, _statusLabel);
    private async void DeleteButton_Click(object? sender, EventArgs e) => await RunPageAsync(OnDeleteStaffAsync, _statusLabel);
    private async void RefreshButton_Click(object? sender, EventArgs e)
    {
        ClearEditor();
        await RunPageAsync(LoadStaffAsync, _statusLabel);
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
        _chkEditActive.Checked = s.IsActive;
    }

    private void ClearEditor()
    {
        _txtEditUsername.Clear();
        _txtEditPassword.Clear();
        _txtEditFullName.Clear();
        if (_cmbEditRole.Items.Count > 0) _cmbEditRole.SelectedIndex = 0;
        _chkEditActive.Checked = true;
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
            MessageBox.Show(this, "Vui lòng nhập đầy đủ Tên đăng nhập, Mật khẩu và Họ tên ở khung thông tin phía trên.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditUsername.Focus();
            return;
        }
        if (_cmbEditRole.SelectedValue is not int roleId || roleId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn vai trò.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            await CurrentAsync(Service(_staffService).CreateStaffAsync(username, password, fullName, roleId, _chkEditActive.Checked));
            _statusLabel.Text = $"Đã thêm tài khoản '{username}' thành công.";
            _statusLabel.ForeColor = Theme.Green;
            ClearEditor();
            await LoadStaffAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(ex.Message, "Lỗi thêm nhân sự", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnEditStaffAsync()
    {
        var selected = GetSelectedStaff();
        if (selected == null)
        {
            MessageBox.Show("Vui lòng chọn một tài khoản để sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var fullName = _txtEditFullName.Text.Trim();
        if (string.IsNullOrWhiteSpace(fullName) || _cmbEditRole.SelectedValue is not int roleId || roleId <= 0)
        {
            MessageBox.Show(this, "Vui lòng nhập Họ và tên và chọn Vai trò hợp lệ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            await CurrentAsync(Service(_staffService).UpdateStaffAsync(selected.Id, _txtEditPassword.Text, fullName, roleId, _chkEditActive.Checked));
            _statusLabel.Text = $"Đã cập nhật tài khoản '{selected.Username}' thành công.";
            _statusLabel.ForeColor = Theme.Green;
            _txtEditPassword.Clear();
            await LoadStaffAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(ex.Message, "Lỗi cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnDeleteStaffAsync()
    {
        var selected = GetSelectedStaff();
        if (selected == null)
        {
            MessageBox.Show("Vui lòng chọn một tài khoản để xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"Bạn có chắc chắn muốn xóa tài khoản '{selected.Username}' ({selected.FullName}) không?",
            "Xác nhận xóa",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            try
            {
                await CurrentAsync(Service(_staffService).DeleteStaffAsync(selected.Id));
                _statusLabel.Text = $"Đã xóa tài khoản '{selected.Username}' thành công.";
                _statusLabel.ForeColor = Theme.Green;
                await LoadStaffAsync();
            }
            catch (Exception ex) when (!ReadToken.IsCancellationRequested)
            {
                MessageBox.Show(ex.Message, "Không thể xóa nhân sự", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            _allStaff = await CurrentAsync(Service(_staffService).GetStaffAsync(cancellationToken: ReadToken));
            var roles = await CurrentAsync(Service(_staffService).GetRolesAsync(cancellationToken: ReadToken));
            if (IsDisposed || Disposing) return;
            _cmbEditRole.DisplayMember = nameof(RoleOptionDto.Name);
            _cmbEditRole.ValueMember = nameof(RoleOptionDto.Id);
            _cmbEditRole.DataSource = roles.ToList();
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
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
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
             s.RoleName.Contains(kw, StringComparison.OrdinalIgnoreCase)) &&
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
