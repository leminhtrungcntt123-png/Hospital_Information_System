using System.Windows.Forms;
using HIS.BLL.DTOs;
using CoreStaffService = HIS.BLL.Services.IStaffService;
using LegacyStaffService = HIS.BLL.Services.IStaffService;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class AccountSecurityPage : UserControl
{
    private readonly LegacyStaffService? _legacyStaffService;
    private readonly CoreStaffService? _coreStaffService;
    private readonly int _actorId;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private ComboBox _cmbStatus = null!;
    private Button _btnToggleLock = null!;
    private Button _btnUnlockTemp = null!;
    private Button _btnResetPassword = null!;
    private List<AdminAccountRow> _allAccounts = new();
    private bool _isLoading;

    public AccountSecurityPage(LegacyStaffService? legacyStaffService, CoreStaffService? coreStaffService, int actorId)
    {
        _legacyStaffService = legacyStaffService;
        _coreStaffService = coreStaffService;
        _actorId = actorId;

        BuildLayout();
        Load += async (_, _) => await LoadAccountsAsync();
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Khóa / Mở khóa tài khoản",
            "Quản lý trạng thái hoạt động, khóa tạm thời và bảo mật tài khoản.");

        _btnToggleLock = ClassicPageShell.CreateClassicButton("Vô hiệu hóa", 130, ClassicButtonVariant.Danger, AppIcons.Act_Lock);
        _btnUnlockTemp = ClassicPageShell.CreateClassicButton("Mở khóa tạm", 135, ClassicButtonVariant.Success, AppIcons.Act_Refresh);
        _btnResetPassword = ClassicPageShell.CreateClassicButton("Đặt lại mật khẩu", 145, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Default, AppIcons.Act_Refresh);

        _btnToggleLock.Click += async (_, _) => await ToggleLockAsync();
        _btnUnlockTemp.Click += async (_, _) => await UnlockTemporaryAsync();
        _btnResetPassword.Click += async (_, _) => await ResetPasswordAsync();
        btnRefresh.Click += async (_, _) => await LoadAccountsAsync();

        _shell.ToolbarPanel.Controls.AddRange(new Control[] { _btnToggleLock, _btnUnlockTemp, _btnResetPassword, btnRefresh });

        _txtSearch = new TextBox { Width = 260, Margin = new Padding(4), PlaceholderText = "Tìm theo tên, tài khoản..." };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();

        _cmbStatus = new ComboBox { Width = 185, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4) };
        _cmbStatus.Items.AddRange(new object[] { "Tất cả", "Hoạt động", "Khóa tạm", "Vô hiệu hóa" });
        _cmbStatus.SelectedIndex = 0;
        _cmbStatus.SelectedIndexChanged += (_, _) => ApplyFilter();

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        _shell.FilterPanel.Controls.Add(_cmbStatus);

        DataGridViewHelper.ConfigureGrid(_shell.Grid);
        _shell.Grid.SelectionChanged += (_, _) => UpdateActionButtons();
        _shell.Grid.CellClick += (_, _) => UpdateActionButtons();
        _shell.Grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_shell.Grid.Columns[e.ColumnIndex].Name == "TrangThai" && e.Value is string text)
            {
                if (text.StartsWith("Vô hiệu hóa", StringComparison.Ordinal))
                    e.CellStyle!.ForeColor = Theme.Red;
                else if (text.StartsWith("Khóa tạm", StringComparison.Ordinal))
                    e.CellStyle!.ForeColor = Color.DarkOrange;
                else
                    e.CellStyle!.ForeColor = Theme.Green;
            }
        };

        Controls.Add(_shell);
    }

    private static bool IsTemporarilyLocked(AdminAccountRow a, DateTime now) =>
        a.IsActive && a.LockedUntil.HasValue && a.LockedUntil.Value > now;

    private static string FormatStatus(AdminAccountRow a, DateTime now)
    {
        if (!a.IsActive) return "Vô hiệu hóa";
        if (IsTemporarilyLocked(a, now)) return $"Khóa tạm đến {a.LockedUntil!.Value:HH:mm dd/MM/yyyy}";
        return "Hoạt động";
    }

    private AdminAccountRow? GetSelectedAccount()
    {
        if (_shell.Grid.CurrentRow?.Cells["Id"]?.Value is not int accountId) return null;
        return _allAccounts.FirstOrDefault(a => a.Id == accountId);
    }

    private void UpdateActionButtons()
    {
        var account = GetSelectedAccount();
        var now = DateTime.Now;
        if (account == null)
        {
            _btnToggleLock.Text = "Vô hiệu hóa";
            _btnToggleLock.Enabled = false;
            _btnUnlockTemp.Enabled = false;
            _btnResetPassword.Enabled = false;
            return;
        }

        bool isProtectedAdmin = !account.CanChangeStatus
            || account.Username.Equals("admin", StringComparison.OrdinalIgnoreCase);

        _btnToggleLock.Text = account.IsActive ? "Vô hiệu hóa" : "Kích hoạt lại";
        _btnToggleLock.Enabled = _coreStaffService != null && _actorId > 0 && !isProtectedAdmin;
        _btnUnlockTemp.Enabled = _coreStaffService != null && _actorId > 0 && IsTemporarilyLocked(account, now);
        _btnResetPassword.Enabled = _legacyStaffService != null;
    }

    private async Task LoadAccountsAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            if (_coreStaffService != null && _actorId > 0)
            {
                _allAccounts = (await _coreStaffService.GetAdminAccountsAsync(_actorId)).ToList();
                if (IsDisposed || Disposing) return;
                _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (Core IStaffService)";
            }
            else if (_legacyStaffService != null)
            {
                var staff = await _legacyStaffService.GetStaffAsync();
                if (IsDisposed || Disposing) return;
                _allAccounts = staff.Select(s => new AdminAccountRow(
                    s.Id, s.Username, s.FullName, s.RoleCode, s.RoleName, s.DepartmentName, s.IsActive, false, s.LockedUntil, s.FailedLoginCount)).ToList();
                _shell.ConnectionStatusLabel.Text = "Chỉ xem (Khóa/Mở khóa cần Core IStaffService)";
            }
            ApplyFilter();
            UpdateActionButtons();
        }
        catch (Exception ex)
        {
            if (IsDisposed || Disposing) return;
            _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void ApplyFilter()
    {
        string kw = _txtSearch.Text.Trim();
        int statusIdx = _cmbStatus.SelectedIndex;
        var now = DateTime.Now;

        var filtered = _allAccounts.Where(a =>
            (string.IsNullOrEmpty(kw)
                || a.Username.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || a.Name.Contains(kw, StringComparison.OrdinalIgnoreCase))
            && (statusIdx == 0
                || (statusIdx == 1 && a.IsActive && !IsTemporarilyLocked(a, now))
                || (statusIdx == 2 && IsTemporarilyLocked(a, now))
                || (statusIdx == 3 && !a.IsActive)))
            .ToList();

        _shell.Grid.DataSource = filtered.Select(a => new
        {
            a.Id,
            TaiKhoan = a.Username,
            HoTen = a.Name,
            VaiTro = a.RoleName,
            Khoa = a.Department ?? "-",
            TrangThai = FormatStatus(a, now)
        }).ToList();

        void SetHeader(string name, string text)
        {
            if (_shell.Grid.Columns.Contains(name)) _shell.Grid.Columns[name]!.HeaderText = text;
        }
        SetHeader("Id", "Mã TK");
        SetHeader("TaiKhoan", "Tên đăng nhập");
        SetHeader("HoTen", "Họ và tên");
        SetHeader("VaiTro", "Vai trò");
        SetHeader("Khoa", "Khoa");
        SetHeader("TrangThai", "Trạng thái");

        DataGridViewHelper.SetColumnSpecs(_shell.Grid,
            new GridColumnSpec("Id", 7, 68, DataGridViewContentAlignment.MiddleCenter),
            new GridColumnSpec("TaiKhoan", 15, 130, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("HoTen", 20, 170, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("VaiTro", 15, 130, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("Khoa", 18, 150, DataGridViewContentAlignment.MiddleLeft),
            new GridColumnSpec("TrangThai", 25, 210, DataGridViewContentAlignment.MiddleLeft));

        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} bản ghi";
        UpdateActionButtons();
    }

    private async Task ToggleLockAsync()
    {
        if (_coreStaffService == null || _actorId <= 0)
        {
            MessageBox.Show(this, "Chức năng Khóa/Mở khóa chưa kết nối Core IStaffService.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var account = GetSelectedAccount();
        if (account == null) return;

        string actionText = account.IsActive ? "vô hiệu hóa" : "kích hoạt lại";
        var confirm = MessageBox.Show(
            this,
            $"Xác nhận {actionText} tài khoản '{account.Username}' ({account.Name})?",
            "Xác nhận thao tác",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        try
        {
            await _coreStaffService.SetAccountActiveAsync(_actorId, account.Id, !account.IsActive);
            await LoadAccountsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task UnlockTemporaryAsync()
    {
        if (_coreStaffService == null || _actorId <= 0) return;

        var account = GetSelectedAccount();
        if (account == null || !IsTemporarilyLocked(account, DateTime.Now)) return;

        var confirm = MessageBox.Show(
            this,
            $"Xác nhận mở khóa tạm cho tài khoản '{account.Username}' ({account.Name})?",
            "Xác nhận mở khóa tạm",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        try
        {
            await _coreStaffService.UnlockTemporaryLockAsync(_actorId, account.Id);
            await LoadAccountsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể mở khóa tạm", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task ResetPasswordAsync()
    {
        if (_legacyStaffService == null)
        {
            MessageBox.Show(this, "Chưa đăng ký IStaffService.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_shell.Grid.CurrentRow?.Cells["Id"]?.Value is not int accountId)
        {
            MessageBox.Show(this, "Vui lòng chọn một tài khoản.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var account = _allAccounts.FirstOrDefault(a => a.Id == accountId);
        if (account == null) return;

        using var dlg = new Form
        {
            Text = $"Đặt lại mật khẩu - {account.Username}",
            ClientSize = new Size(380, 130),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = UiHelper.BodyFont
        };
        var txtPass = new TextBox { Left = 20, Top = 42, Width = 340, UseSystemPasswordChar = true, PlaceholderText = "Nhập mật khẩu mới (tối thiểu 4 ký tự)" };
        var btnOk = new Button { Text = "Lưu", Left = 175, Top = 82, DialogResult = DialogResult.OK };
        var btnCancel = new Button { Text = "Hủy", Left = 272, Top = 82, DialogResult = DialogResult.Cancel };
        UiHelper.ApplyButtonStyle(btnOk, ClassicButtonVariant.Primary, height: 32, minWidth: 88);
        UiHelper.ApplyButtonStyle(btnCancel, ClassicButtonVariant.Default, height: 32, minWidth: 88);
        btnOk.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtPass.Text) || txtPass.Text.Length < 4)
            {
                MessageBox.Show(dlg, "Mật khẩu mới phải có ít nhất 4 ký tự.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dlg.DialogResult = DialogResult.None;
            }
        };
        dlg.Controls.AddRange(new Control[] { new Label { Text = "Mật khẩu mới:", Left = 20, Top = 18, AutoSize = true }, txtPass, btnOk, btnCancel });
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var staffList = await _legacyStaffService.GetStaffAsync();
            var staff = staffList.FirstOrDefault(s => s.Id == accountId);
            var roles = await _legacyStaffService.GetRolesAsync();
            var role = roles.FirstOrDefault(r => string.Equals(r.Code, staff?.RoleCode, StringComparison.OrdinalIgnoreCase)
                                              || string.Equals(r.Name, account.RoleName, StringComparison.OrdinalIgnoreCase));
            if (role == null)
            {
                MessageBox.Show(this, "Không xác định được vai trò của tài khoản.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            await _legacyStaffService.UpdateStaffAsync(account.Id, txtPass.Text, staff?.FullName ?? account.Name, role.Id, account.IsActive);
            MessageBox.Show(this, $"Đã đặt lại mật khẩu cho '{account.Username}'.", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi đặt lại mật khẩu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
