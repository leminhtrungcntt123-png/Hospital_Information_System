using System.ComponentModel;
using System.Runtime.InteropServices;
using HIS.BLL.Interfaces;
using HIS.BLL.Security;
using HIS.BLL.Services;
using HIS.WinForms.Controls;
using HIS.WinForms.Infrastructure;
using HIS.WinForms.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms;

public partial class MainForm : Form
{
    private const int WM_NCHITTEST = 0x0084;
    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;
    private const int ResizeBorder = 6;

    private readonly IServiceProvider? _serviceProvider;
    private readonly UserSession? _session;
    private UserControl? _currentPage;

    public bool LogoutRequested { get; private set; }

    private readonly ToolStripMenuItem _menuItemStaff = new("Quản lý nhân sự và tài khoản");
    private readonly ToolStripMenuItem _menuItemDepartment = new("Quản lý khoa và phòng");
    private readonly ToolStripMenuItem _menuItemCatalog = new("Quản lý danh mục (Phòng, DV, Thuốc, BHYT)");
    private readonly ToolStripMenuItem _menuItemScheduling = new("Quản lý lịch trực và sinh slot");
    private readonly NavButton _btnNavScheduling = new();
    private readonly NavButton _btnNavCompletedRecords = new();
    private readonly NavButton _btnNavParaclinical = new();

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    // Constructor không tham số để Visual Studio Designer có thể mở form
    public MainForm() : this(null!, null!)
    {
    }

    // Constructor dùng Dependency Injection khi chạy thật
    public MainForm(IServiceProvider serviceProvider, UserSession session)
    {
        _serviceProvider = serviceProvider;
        _session = session;

        InitializeComponent();
        Disposed += (_, _) =>
        {
            // Direct disposal (including Designer hosts) can bypass FormClosing.
            if (_closing) return;
            _closing = true;
            _ = _shellLifetime.StopAsync();
            RetireCurrentPage();
        };
        DoubleBuffered = true;
        KeyPreview = true;

        ConfigureNavLabels();
        BuildSessionMenu();
        WireNavigation();
        WireToolbar();
        WireWindowChrome();

        lblBadgeReception.BringToFront();
        lblBadgeExamination.BringToFront();

        ApplySession();
        ApplyPermissions();

        NavigateDefaultLandingPage();

        if (LicenseManager.UsageMode == LicenseUsageMode.Runtime)
        {
            UpdateClock();
            clockTimer.Start();
            lblBadgeReception.Visible = false;
            lblBadgeExamination.Visible = false;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyPermissions();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        if (LicenseManager.UsageMode != LicenseUsageMode.Designtime)
        {
            MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg != WM_NCHITTEST || WindowState != FormWindowState.Normal)
        {
            return;
        }

        if (m.Result != (IntPtr)HTCLIENT)
        {
            return;
        }

        long lParam = m.LParam.ToInt64();
        int screenX = (short)(lParam & 0xFFFF);
        int screenY = (short)((lParam >> 16) & 0xFFFF);
        Point point = PointToClient(new Point(screenX, screenY));

        bool left = point.X <= ResizeBorder;
        bool right = point.X >= ClientSize.Width - ResizeBorder;
        bool top = point.Y <= ResizeBorder;
        bool bottom = point.Y >= ClientSize.Height - ResizeBorder;

        if (top && left)
            m.Result = (IntPtr)HTTOPLEFT;
        else if (top && right)
            m.Result = (IntPtr)HTTOPRIGHT;
        else if (bottom && left)
            m.Result = (IntPtr)HTBOTTOMLEFT;
        else if (bottom && right)
            m.Result = (IntPtr)HTBOTTOMRIGHT;
        else if (left)
            m.Result = (IntPtr)HTLEFT;
        else if (right)
            m.Result = (IntPtr)HTRIGHT;
        else if (top)
            m.Result = (IntPtr)HTTOP;
        else if (bottom)
            m.Result = (IntPtr)HTBOTTOM;
    }

    private void ConfigureNavLabels()
    {
        btnNavInpatient.Text = "Nội trú & Sinh hiệu";
        btnNavPharmacy.Text = "Thu ngân & VietQR";
        lblNavGroupParaclinical.Text = "TÀI CHÍNH & BÁO CÁO";
    }

    private void WireWindowChrome()
    {
        titleBarPanel.MouseDown += TitleBarMouseDown;
        lblAppTitle.MouseDown += TitleBarMouseDown;
        logoMark.MouseDown += TitleBarMouseDown;

        titleBarPanel.DoubleClick += (_, _) => ToggleMaximize();
        lblAppTitle.DoubleClick += (_, _) => ToggleMaximize();

        btnMinimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        btnMaximize.Click += (_, _) => ToggleMaximize();
        btnClose.Click += (_, _) => Close();

        Resize += (_, _) => btnMaximize.Text = WindowState == FormWindowState.Maximized ? "❐" : "□";
    }

    private void TitleBarMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;

        ReleaseCapture();
        SendMessage(Handle, 0x00A1, HTCAPTION, 0);
    }

    private void ToggleMaximize()
    {
        if (WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Normal;
        }
        else
        {
            MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
            WindowState = FormWindowState.Maximized;
        }
    }

    private void BuildSessionMenu()
    {
        menuSystem.Items.Add(_menuItemStaff);
        menuSystem.Items.Add(_menuItemDepartment);
        menuSystem.Items.Add(_menuItemCatalog);
        menuSystem.Items.Add(_menuItemScheduling);
    }

    private void WireNavigation()
    {
        btnNavDashboard.Click += (_, _) => ShowDashboard();

        btnNavReception.Click += (_, _) => ShowPlaceholder(
            "reception",
            "Tiếp đón & Hàng đợi",
            "Check-in lịch hẹn, đăng ký khám trực tiếp và điều phối số thứ tự (Phase 1).");

        btnNavPatients.Click += (_, _) => ShowPlaceholder(
            "patients",
            "Quản lý bệnh nhân",
            "Tra cứu hồ sơ hành chính và lịch sử khám chữa bệnh.");

        btnNavExamination.Click += (_, _) => ShowConsultationPage();

        btnNavInpatient.Click += (_, _) => ShowInpatientManagement();

        _btnNavScheduling.Text = "Lịch trực & Slot";
        _btnNavScheduling.UseMnemonic = false;
        _btnNavScheduling.Size = new Size(262, 51);
        _btnNavScheduling.Name = "btnNavScheduling";
        _btnNavScheduling.Click += (_, _) => ShowSchedulingPage();
        navHost.Controls.Add(_btnNavScheduling);

        _btnNavCompletedRecords.Text = "Hồ sơ đã hoàn tất";
        _btnNavCompletedRecords.UseMnemonic = false;
        _btnNavCompletedRecords.Size = new Size(262, 51);
        _btnNavCompletedRecords.Name = "btnNavCompletedRecords";
        _btnNavCompletedRecords.Click += (_, _) => ShowCompletedRecordsPage();
        navHost.Controls.Add(_btnNavCompletedRecords);

        _btnNavParaclinical.Text = "Cận lâm sàng";
        _btnNavParaclinical.UseMnemonic = false;
        _btnNavParaclinical.Size = new Size(262, 51);
        _btnNavParaclinical.Name = "btnNavParaclinical";
        _btnNavParaclinical.Click += (_, _) => ShowParaclinicalPage();
        navHost.Controls.Add(_btnNavParaclinical);

        btnNavPharmacy.Click += (_, _) => ShowPlaceholder(
            "pharmacy",
            "Kho thuốc & Dược",
            "Quản lý cấp phát thuốc theo đơn bác sĩ và tồn kho dược phẩm.");

        btnNavReports.Click += (_, _) => ShowReportsPage();

        lblBadgeReception.Click += (_, _) => btnNavReception.PerformClick();
        lblBadgeExamination.Click += (_, _) => btnNavExamination.PerformClick();

        btnMenuSystem.Click += (_, _) => menuSystem.Show(btnMenuSystem, new Point(0, btnMenuSystem.Height));
        btnMenuCatalog.Click += (_, _) => ShowCatalogPage();
        btnMenuReports.Click += (_, _) => ShowReportsPage();
        menuItemAdmin.Click += (_, _) => ShowReportsPage();
        _menuItemStaff.Click += (_, _) => ShowStaffPage();
        _menuItemDepartment.Click += (_, _) => ShowDepartmentPage();
        _menuItemCatalog.Click += (_, _) => ShowCatalogPage();
        _menuItemScheduling.Click += (_, _) => _btnNavScheduling.PerformClick();
        btnSettings.Click += (_, _) => menuItemAdmin.PerformClick();

        btnHelp.Click += (_, _) => MessageBox.Show(
            this,
            "Hệ thống quản lý bệnh viện MediCare HIS (WinForms).\nLiên hệ phòng Công nghệ thông tin khi cần hỗ trợ.",
            "Trợ giúp sử dụng",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);

        btnLogout.Click += (_, _) =>
        {
            DialogResult result = MessageBox.Show(
                this,
                "Bạn có muốn đăng xuất khỏi hệ thống?",
                "Đăng xuất",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (result != DialogResult.Yes)
            {
                return;
            }

            LogoutRequested = true;
            Close();
        };
    }

    private void WireToolbar()
    {
        btnNewReception.Click += (_, _) => btnNavReception.PerformClick();

        btnRefresh.Click += async (_, _) =>
        {
            if (_currentPage is DashboardPage dashboardPage)
            {
                await dashboardPage.RefreshAsync();
            }
        };

        btnNotifications.Click += (_, _) => MessageBox.Show(
            this,
            "Chưa có thông báo mới từ hệ thống.",
            "Thông báo",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);

        txtGlobalSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;

            e.SuppressKeyPress = true;
            btnNavPatients.PerformClick();
        };

        toolTip.SetToolTip(btnRefresh, "Làm mới");
        toolTip.SetToolTip(btnNotifications, "Thông báo");
        toolTip.SetToolTip(btnLogout, "Đăng xuất");
    }

    private void ShowDashboard()
    {
        if (!EnsureAccess(RolePermissions.Dashboard))
        {
            return;
        }

        SetActiveNav(btnNavDashboard);
        ShowPage(sp =>
        {
            var page = new DashboardPage(sp, _session);
            page.NavigateRequested += OpenView;
            return page;
        });
    }

    private void ShowReceptionPage()
    {
        if (!EnsureAccess(RolePermissions.Reception))
        {
            return;
        }

        if (_serviceProvider is null || _session is null || _session.AccountId <= 0)
        {
            ShowPlaceholder("reception", "Tiếp đón & Hàng đợi", "Cần đăng nhập và kết nối cơ sở dữ liệu.");
            return;
        }

        SetActiveNav(btnNavReception);
        ShowPage(sp => sp?.GetService<IReceptionService>() is { } service
            ? new ReceptionPage(service, _session.AccountId)
            : new PlaceholderPage("Tiếp đón & Hàng đợi", "Cần đăng nhập và kết nối cơ sở dữ liệu."));
    }

    private void ShowVitalSignsPage()
    {
        if (!EnsureAccess(RolePermissions.Nurse))
        {
            return;
        }

        if (_serviceProvider is null || _session is null || _session.AccountId <= 0)
        {
            ShowPlaceholder("nurse", "Điều dưỡng & Sinh hiệu", "Cần đăng nhập và kết nối cơ sở dữ liệu.");
            return;
        }

        SetActiveNav(btnNavInpatient);
        ShowPage(sp => sp?.GetService<IVitalSignsService>() is { } service
            ? new VitalSignsPage(service, _session.AccountId)
            : new PlaceholderPage("Điều dưỡng & Sinh hiệu", "Cần đăng nhập và kết nối cơ sở dữ liệu."));
    }

    private void ShowInpatientManagement()
    {
        if (!CanAccess(RolePermissions.Inpatient) && !CanAccess(RolePermissions.Nurse))
        {
            MessageBox.Show(
                this,
                "Tài khoản hiện tại không có quyền truy cập phân hệ Nội trú.",
                "Không đủ quyền",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        int actorId = _session?.AccountId ?? 0;

        SetActiveNav(btnNavInpatient);
        ShowPage(sp => new InpatientTreatmentPage(
            sp?.GetService<IInpatientService>(), sp?.GetService<IDepartmentService>(), actorId));
    }
    private void ShowPlaceholder(string key, string title, string subtitle)
    {
        string? module = ModuleForKey(key);
        if (module != null && !EnsureAccess(module))
        {
            return;
        }

        SetActiveNav(GetNavButton(key));
        ShowPage(_ => new PlaceholderPage(title, subtitle));
    }

    private void ShowConsultationPage()
    {
        if (!EnsureAccess(RolePermissions.Examination) || _serviceProvider == null || _session == null) return;
        SetActiveNav(btnNavExamination);
        ShowPage(sp => new ConsultationPage(
            sp!.GetRequiredService<IDoctorService>(),
            sp!.GetRequiredService<IQueueService>(),
            sp!.GetRequiredService<IVitalSignsService>(),
            sp!.GetRequiredService<IHospitalCatalogService>(),
            sp!.GetRequiredService<IDepartmentService>(),
            sp!.GetRequiredService<IDepartmentHeadService>(),
            _session));
    }

    private void ShowSchedulingPage()
    {
        if (!EnsureAccess(RolePermissions.Scheduling) || _serviceProvider == null || _session == null) return;
        SetActiveNav(_btnNavScheduling);
        ShowPage(sp => new SchedulingPage(
            sp!.GetRequiredService<IDepartmentHeadService>(),
            sp!.GetRequiredService<IDoctorService>(),
            sp!.GetRequiredService<IDepartmentService>(),
            sp!.GetRequiredService<ISlotGenerationService>(),
            sp!.GetRequiredService<IScheduleChangeService>(),
            _session));
    }

    private void ShowCompletedRecordsPage()
    {
        if (!EnsureAccess(RolePermissions.Examination) || _serviceProvider == null || _session == null) return;
        SetActiveNav(_btnNavCompletedRecords);
        ShowPage(sp => new CompletedRecordsPage(
            sp!.GetRequiredService<IDoctorService>(),
            sp!.GetRequiredService<IDepartmentHeadService>(),
            _session));
    }

    private void ShowParaclinicalPage()
    {
        if (!EnsureAccess(RolePermissions.Examination) || _serviceProvider == null || _session == null) return;
        SetActiveNav(_btnNavParaclinical);
        ShowPage(sp => new ParaclinicalPage(
            sp!.GetRequiredService<IDoctorService>(),
            sp!.GetRequiredService<IHospitalCatalogService>(),
            _session));
    }

    private void ShowStaffPage()
    {
        if (!EnsureAccess(RolePermissions.Staff) || _serviceProvider == null) return;
        SetActiveNav(null);
        ShowPage(sp => new StaffPage(sp!.GetRequiredService<IStaffService>()));
    }

    private void ShowDepartmentPage()
    {
        if (!EnsureAccess(RolePermissions.Department) || _serviceProvider == null) return;
        SetActiveNav(null);
        ShowPage(sp => new DepartmentPage(sp!.GetRequiredService<IDepartmentService>()));
    }

    private void ShowCatalogPage()
    {
        if (!EnsureAccess(RolePermissions.Catalog) || _serviceProvider == null) return;
        SetActiveNav(null);
        ShowPage(sp => new CatalogPage(
            sp!.GetRequiredService<IHospitalCatalogService>(),
            sp!.GetRequiredService<IDepartmentService>()));
    }

    private void ShowReportsPage()
    {
        if (!EnsureAccess(RolePermissions.Reports) || _serviceProvider == null || _session == null) return;
        SetActiveNav(btnNavReports);
        ShowPage(sp => new ReportsPage(sp!.GetRequiredService<IAdminReportService>(), _session));
    }

    private readonly PageLifetime _shellLifetime = new();
    private readonly List<Task> _retiring = [];
    private IServiceScope? _currentPageScope;
    private PageServices? _pageServices;
    private bool _closing;
    private bool _canClose;

    private void ShowPage(Func<IServiceProvider?, UserControl> createPage)
    {
        if (_closing || IsDisposed || Disposing) return;
        var scope = _serviceProvider?.CreateScope();
        var services = scope == null ? null : new PageServices(scope.ServiceProvider);
        UserControl page;
        try
        {
            page = createPage(services);
            if (page is OperationPage operationPage && scope != null)
                operationPage.Runner = scope.ServiceProvider.GetRequiredService<IUiOperationRunner>();
        }
        catch
        {
            scope?.Dispose();
            throw;
        }

        contentHostPanel.SuspendLayout();
        try
        {
            RetireCurrentPage();
            _currentPage = page;
            _currentPageScope = scope;
            _pageServices = services;
            page.Dock = DockStyle.Fill;
            contentHostPanel.Controls.Add(page);
        }
        catch
        {
            RetireCurrentPage();
            throw;
        }
        finally
        {
            contentHostPanel.ResumeLayout();
        }
    }

    private void RetireCurrentPage()
    {
        if (_currentPage is not { } page) return;
        var scope = _currentPageScope;
        var services = _pageServices;
        _currentPage = null;
        _currentPageScope = null;
        _pageServices = null;
        if (!contentHostPanel.IsDisposed) contentHostPanel.Controls.Remove(page);
        _retiring.RemoveAll(task => task.IsCompleted);
        _retiring.Add(ReleasePageAsync(page, scope, services));
    }

    private static async Task ReleasePageAsync(UserControl page, IServiceScope? scope, PageServices? services)
    {
        try
        {
            if (page is OperationPage operations) await operations.Lifetime.StopAsync();
            if (page is SchedulingPage scheduling) await scheduling.Lifetime.StopAsync();
            if (services != null) await services.DrainAsync();
            page.Dispose();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError(ex.ToString());
        }
        finally
        {
            try
            {
                if (scope is IAsyncDisposable owner) await owner.DisposeAsync();
                else scope?.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.ToString());
            }
        }
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (_canClose)
        {
            base.OnFormClosing(e);
            return;
        }

        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        Enabled = false;
        RetireCurrentPage();
        await _shellLifetime.StopAsync();
        await Task.WhenAll(_retiring);
        if (LogoutRequested) _session?.SignOut();
        _canClose = true;
        if (!IsDisposed && IsHandleCreated) BeginInvoke(Close);
    }

    private void OpenView(string view)
    {
        switch (view)
        {
            case "dashboard":
                ShowDashboard();
                break;
            case "patients":
                btnNavPatients.PerformClick();
                break;
            case "examination":
                btnNavExamination.PerformClick();
                break;
            case "nurse":
            case "inpatient":
                btnNavInpatient.PerformClick();
                break;
            case "cashier":
            case "pharmacy":
                btnNavPharmacy.PerformClick();
                break;
            case "scheduling":
                _btnNavScheduling.PerformClick();
                break;
            case "reports":
                btnNavReports.PerformClick();
                break;
            default:
                btnNavReception.PerformClick();
                break;
        }
    }

    private void SetActiveNav(NavButton? active)
    {
        NavButton[] buttons =
        [
            btnNavDashboard,
            btnNavReception,
            btnNavPatients,
            btnNavExamination,
            btnNavInpatient,
            _btnNavScheduling,
            btnNavPharmacy,
            btnNavReports
        ];

        foreach (NavButton button in buttons)
        {
            button.Active = ReferenceEquals(button, active);
        }
    }

    private NavButton? GetNavButton(string key) => key switch
    {
        "dashboard" => btnNavDashboard,
        "reception" => btnNavReception,
        "patients" => btnNavPatients,
        "examination" => btnNavExamination,
        "nurse" => btnNavInpatient,
        "scheduling" => _btnNavScheduling,
        "cashier" => btnNavPharmacy,
        "reports" => btnNavReports,
        _ => null
    };

    private void ApplySession()
    {
        if (_session?.User is null)
        {
            return;
        }

        accountName.Text = _session.FullName;
        accountRole.Text = string.IsNullOrWhiteSpace(_session.DepartmentName)
            ? _session.RoleName
            : $"{_session.RoleName} · {_session.DepartmentName}";
        accountAvatar.Text = GetInitials(_session.FullName);
    }

    private void ApplyPermissions()
    {
        bool isAdmin = _session?.IsAdmin ?? false;
        bool isNurse = _session?.IsNurse ?? false;
        bool isCashier = _session?.IsCashierAccount ?? false;
        bool isDepartmentHead = _session?.IsDepartmentHead == true;
        bool isDoctor = _session?.IsDoctor == true;
        if (isAdmin || isNurse || isCashier || isDepartmentHead || isDoctor)
        {
            EnsureAdminClassicShell();
            return;
        }

        bool canDashboard = CanAccess(RolePermissions.Dashboard);
        bool canReception = CanAccess(RolePermissions.Reception);
        bool canPatients = CanAccess(RolePermissions.Patients);
        bool canExamination = CanAccess(RolePermissions.Examination);
        bool canNurse = CanAccess(RolePermissions.Nurse) || CanAccess(RolePermissions.Inpatient);
        bool canScheduling = CanAccess(RolePermissions.Scheduling);
        bool canCashier = CanAccess(RolePermissions.Cashier);
        bool canReports = CanAccess(RolePermissions.Reports);

        bool hideTopMenuBar = _session?.IsDoctor == true || _session?.IsDepartmentHead == true;
        menuBarPanel.Visible = !hideTopMenuBar;
        _btnNavScheduling.Text = (_session?.IsAdmin == true || _session?.IsDepartmentHead == true)
            ? "Lịch trực & Slot"
            : "Lịch trực của tôi";
        btnMenuSystem.Visible = isAdmin;
        btnMenuBusiness.Visible = !hideTopMenuBar;
        btnMenuCatalog.Visible = !hideTopMenuBar;
        btnMenuReports.Visible = !hideTopMenuBar;
        btnMenuHelp.Visible = !hideTopMenuBar;
        menuItemAdmin.Visible = isAdmin;
        _menuItemStaff.Visible = isAdmin;
        _menuItemDepartment.Visible = isAdmin;
        _menuItemCatalog.Visible = isAdmin;
        _menuItemScheduling.Visible = isAdmin || canScheduling;
        btnSettings.Visible = isAdmin;
        btnHelp.Top = isAdmin ? 51 : 9;

        btnNewReception.Visible = canReception;

        txtGlobalSearch.Enabled = canPatients;
        if (!txtGlobalSearch.Enabled)
        {
            txtGlobalSearch.PlaceholderText = "Không có quyền tra cứu bệnh nhân";
        }

        LayoutMenuBar(isAdmin);
        LayoutNavigation(canDashboard, canReception, canPatients, canExamination, canNurse, canScheduling, canCashier, canReports);
    }

    private void NavigateDefaultLandingPage()
    {
        if (_session?.IsAdmin == true
            || _session?.IsNurse == true
            || _session?.IsCashierAccount == true
            || _session?.IsDepartmentHead == true
            || _session?.IsDoctor == true)
        {
            NavigateAdminDefault();
            return;
        }

        if (_session?.IsCashierAccount == true && CanAccess(RolePermissions.Cashier))
        {
            btnNavPharmacy.PerformClick();
            return;
        }

        string roleCode = _session?.RoleCode?.Trim().ToUpperInvariant() ?? string.Empty;

        switch (roleCode)
        {
            case RolePermissions.AdminRole when CanAccess(RolePermissions.Dashboard):
                ShowDashboard();
                break;
            case RolePermissions.DepartmentHeadRole when _session?.IsParaclinicalDepartment == true && CanAccess(RolePermissions.Examination):
                _btnNavParaclinical.PerformClick();
                break;
            case RolePermissions.DepartmentHeadRole when CanAccess(RolePermissions.Scheduling):
                _btnNavScheduling.PerformClick();
                break;
            case RolePermissions.DoctorRole when _session?.IsParaclinicalDepartment == true && CanAccess(RolePermissions.Examination):
                _btnNavParaclinical.PerformClick();
                break;
            case RolePermissions.DoctorRole when CanAccess(RolePermissions.Examination):
                btnNavExamination.PerformClick();
                break;
            case RolePermissions.CashierRole when CanAccess(RolePermissions.Cashier):
                btnNavPharmacy.PerformClick();
                break;
            case RolePermissions.NurseRole when CanAccess(RolePermissions.Reception):
                btnNavReception.PerformClick();
                break;
            default:
                if (CanAccess(RolePermissions.Dashboard))
                    ShowDashboard();
                else if (CanAccess(RolePermissions.Reception))
                    btnNavReception.PerformClick();
                else if (CanAccess(RolePermissions.Examination))
                    btnNavExamination.PerformClick();
                else if (CanAccess(RolePermissions.Cashier))
                    btnNavPharmacy.PerformClick();
                else if (CanAccess(RolePermissions.Scheduling))
                    _btnNavScheduling.PerformClick();
                else
                    ShowPlaceholder("dashboard", "Bàn làm việc", "Không gian làm việc nội bộ.");
                break;
        }
    }

    private void LayoutMenuBar(bool isAdmin)
    {
        int x = 7;

        foreach (Button button in new[] { btnMenuSystem, btnMenuBusiness, btnMenuCatalog, btnMenuReports, btnMenuHelp })
        {
            if (button == btnMenuSystem && !isAdmin)
            {
                continue;
            }

            button.Left = x;
            x += button.Width;
        }
    }

    private void LayoutNavigation(
        bool canDashboard,
        bool canReception,
        bool canPatients,
        bool canExamination,
        bool canNurse,
        bool canScheduling,
        bool canCashier,
        bool canReports)
    {
        int y = 0;

        if (canDashboard)
        {
            y = PlaceNavLabel(lblNavGroupOverview, y, true);
            y = PlaceNavButton(btnNavDashboard, null, y, true);
            y += 12;
        }
        else
        {
            lblNavGroupOverview.Visible = false;
            btnNavDashboard.Visible = false;
        }

        bool isClsDept = _session?.IsParaclinicalDepartment == true;
        bool showClinicalExam = canExamination && !isClsDept;
        bool showParaclinical = canExamination && isClsDept;

        bool clinicalVisible = canReception || canPatients || canExamination || canNurse || canScheduling;
        if (clinicalVisible)
        {
            y = PlaceNavLabel(lblNavGroupClinical, y, true);
            y = PlaceNavButton(btnNavReception, lblBadgeReception, y, canReception);
            y = PlaceNavButton(btnNavPatients, null, y, canPatients);
            y = PlaceNavButton(btnNavExamination, lblBadgeExamination, y, showClinicalExam);
            y = PlaceNavButton(_btnNavCompletedRecords, null, y, showClinicalExam);
            y = PlaceNavButton(_btnNavParaclinical, null, y, showParaclinical);
            y = PlaceNavButton(btnNavInpatient, null, y, canNurse);
            y = PlaceNavButton(_btnNavScheduling, null, y, canScheduling);
        }
        else
        {
            lblNavGroupClinical.Visible = false;
            btnNavReception.Visible = false;
            btnNavPatients.Visible = false;
            btnNavExamination.Visible = false;
            _btnNavCompletedRecords.Visible = false;
            _btnNavParaclinical.Visible = false;
            btnNavInpatient.Visible = false;
            _btnNavScheduling.Visible = false;
            lblBadgeReception.Visible = false;
            lblBadgeExamination.Visible = false;
        }

        bool financeVisible = canCashier || canReports;
        if (financeVisible)
        {
            y += 12;
            y = PlaceNavLabel(lblNavGroupParaclinical, y, true);
            y = PlaceNavButton(btnNavPharmacy, null, y, canCashier);
            y = PlaceNavButton(btnNavReports, null, y, canReports);
        }
        else
        {
            lblNavGroupParaclinical.Visible = false;
            btnNavPharmacy.Visible = false;
            btnNavReports.Visible = false;
        }
    }

    private static int PlaceNavLabel(Label label, int y, bool visible)
    {
        label.Visible = visible;
        if (!visible)
        {
            return y;
        }

        label.Top = y;
        label.BringToFront();
        return y + 24;
    }

    private static int PlaceNavButton(Button button, Label? badge, int y, bool visible)
    {
        button.Visible = visible;

        if (!visible)
        {
            if (badge != null)
            {
                badge.Visible = false;
            }

            return y;
        }

        button.Top = y;
        button.BringToFront();
        if (badge != null)
        {
            badge.Top = y + 16;
            badge.BringToFront();
        }

        return y + 55;
    }

    private bool CanAccess(string module) => _session?.Can(module) ?? true;

    private bool EnsureAccess(string module)
    {
        if (CanAccess(module))
        {
            return true;
        }

        MessageBox.Show(
            this,
            "Bạn không có quyền truy cập chức năng này.",
            "Phân quyền",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);

        return false;
    }

    private static string? ModuleForKey(string key) => key switch
    {
        "dashboard" => RolePermissions.Dashboard,
        "reception" => RolePermissions.Reception,
        "patients" => RolePermissions.Patients,
        "examination" => RolePermissions.Examination,
        "nurse" => RolePermissions.Nurse,
        "cashier" => RolePermissions.Cashier,
        "scheduling" => RolePermissions.Scheduling,
        "reports" => RolePermissions.Reports,
        "admin" => RolePermissions.Admin,
        "staff" => RolePermissions.Staff,
        "department" => RolePermissions.Department,
        "catalog" => RolePermissions.Catalog,
        _ => null
    };

    private static string GetInitials(string name)
    {
        string[] parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0)
        {
            return "?";
        }

        if (parts.Length == 1)
        {
            return parts[0].Length >= 2
                ? parts[0][..2].ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        return $"{parts[^2][0]}{parts[^1][0]}".ToUpperInvariant();
    }

    private void ClockTimer_Tick(object? sender, EventArgs e) => UpdateClock();

    private void UpdateClock()
    {
        DateTime now = DateTime.Now;
        lblStatusRight.Text = $"MediCare HIS          {now:HH:mm:ss}";
        lblSessionDate.Text = now.ToString("dd/MM/yyyy HH:mm");
    }
}
