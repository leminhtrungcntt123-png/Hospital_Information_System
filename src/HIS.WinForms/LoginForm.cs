using HIS.BLL.DTOs;
using HIS.BLL.Security;
using HIS.BLL.Services;

namespace HIS.WinForms;

public partial class LoginForm : Form
{
    private readonly IAuthService _authService;
    private readonly UserSession _session;
    private bool _busy;

    // Constructor không tham số để Visual Studio Designer có thể mở form
    public LoginForm() : this(null!, null!)
    {
    }

    public LoginForm(IAuthService authService, UserSession session)
    {
        _authService = authService;
        _session = session;

        InitializeComponent();

        btnLogin.Click += async (_, _) => await SignInAsync();
        chkShowPassword.CheckedChanged += (_, _) => txtPassword.UseSystemPasswordChar = !chkShowPassword.Checked;
        txtUsername.TextChanged += (_, _) => ClearError();
        txtPassword.TextChanged += (_, _) => ClearError();
        KeyDown += LoginForm_KeyDown;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        txtUsername.Focus();
    }

    private void LoginForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape && !_busy)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }

    private async Task SignInAsync()
    {
        if (_busy)
        {
            return;
        }

        string username = txtUsername.Text.Trim();
        string password = txtPassword.Text;

        if (username.Length == 0)
        {
            ShowError("Vui lòng nhập tên đăng nhập.");
            txtUsername.Focus();
            return;
        }

        if (password.Length == 0)
        {
            ShowError("Vui lòng nhập mật khẩu.");
            txtPassword.Focus();
            return;
        }

        SetBusy(true);

        try
        {
            var result = await _authService.LoginAsync(new LoginRequest(username, password));

            if (!result.IsSuccess || result.Value is null)
            {
                ShowError(string.IsNullOrWhiteSpace(result.Error.Message)
                    ? "Đăng nhập thất bại."
                    : result.Error.Message);
                txtPassword.SelectAll();
                txtPassword.Focus();
                return;
            }

            if (!RolePermissions.IsStaffRole(result.Value.Role))
            {
                ShowError("Tài khoản Bệnh nhân chỉ sử dụng trên Cổng Web Bệnh nhân, không có quyền đăng nhập ứng dụng nội bộ.");
                txtPassword.SelectAll();
                txtPassword.Focus();
                return;
            }

            _session.SignIn(result.Value);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            ShowError("Không thể kết nối cơ sở dữ liệu. Vui lòng kiểm tra lại dịch vụ PostgreSQL.\nChi tiết: " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        btnLogin.Enabled = !busy;
        btnLogin.Text = busy ? "Đang xử lý..." : "ĐĂNG NHẬP VÀO HỆ THỐNG";
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }

    private void ShowError(string message) => lblError.Text = message;

    private void ClearError()
    {
        if (lblError.Text.Length > 0)
        {
            lblError.Text = string.Empty;
        }
    }
}
