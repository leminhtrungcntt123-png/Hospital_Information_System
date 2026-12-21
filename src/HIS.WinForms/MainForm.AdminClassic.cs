using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Security;
using HIS.DAL;
using HIS.WinForms.Navigation;
using HIS.WinForms.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms;

public partial class MainForm
{
    private bool _adminClassicInitialized;
    private IReadOnlyList<AdminNavGroup> _adminGroups = Array.Empty<AdminNavGroup>();

    private Panel? _adminTopNavPanel;
    private FlowLayoutPanel? _adminTopBarFlow;
    private Panel? _adminSidebarPanel;
    private Panel? _adminSidebarScrollPanel;
    private StatusStrip? _adminStatusStrip;
    private ToolStripStatusLabel? _adminStatusDb;
    private ToolStripStatusLabel? _adminStatusUser;
    private ToolStripStatusLabel? _adminStatusAccount;
    private ToolStripStatusLabel? _adminStatusDateTime;

    private readonly List<Button> _adminSidebarButtons = new();
    private AdminNavItem? _activeAdminItem;
    private IServiceScope? _currentPageScope;

    private void EnsureAdminClassicShell()
    {
        if (_adminClassicInitialized)
        {
            return;
        }

        _adminClassicInitialized = true;
        UiHelper.ApplyDarkBlueTitleBar(this);
        HandleCreated += (_, _) => UiHelper.ApplyDarkBlueTitleBar(this);

        // Cửa sổ Windows Desktop Classic chuẩn DevExpress
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowIcon = true;
        MinimizeBox = true;
        MaximizeBox = true;
        ControlBox = true;
        Text = "Hệ thống quản lý phòng khám - MedCare Clinic";
        BackColor = ThemeColors.ContentBackground;
        ForeColor = ThemeColors.Text;
        Font = ClassicThemeHelper.BodyFont;
        var wa = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(900, Math.Max(640, wa.Width - 24)), Math.Min(600, Math.Max(480, wa.Height - 24)));

        // Ẩn toàn bộ chrome/sidebar giao diện cũ
        titleBarPanel.Visible = false;
        menuBarPanel.Visible = false;
        sidebarPanel.Visible = false;
        toolbarPanel.Visible = false;
        statusBarPanel.Visible = false;

        workspacePanel.Dock = DockStyle.Fill;
        workspacePanel.BackColor = ThemeColors.ContentBackground;
        contentHostPanel.Dock = DockStyle.Fill;
        contentHostPanel.BackColor = ThemeColors.ContentBackground;
        contentHostPanel.Padding = new Padding(0);

        BuildAdminTopNav();
        BuildAdminSidebar();
        BuildAdminStatusBar();

        Controls.Add(_adminSidebarPanel!);
        Controls.Add(_adminTopNavPanel!);
        Controls.Add(_adminStatusStrip!);

        // Thứ tự Z-order chuẩn cho WinForms Dock: control ở cuối được dock trước
        _adminStatusStrip!.SendToBack();
        _adminTopNavPanel!.SendToBack();
        workspacePanel.BringToFront();

        _adminGroups = (_session?.IsAdmin ?? false)
            ? AdminNavigation.BuildGroups(_session, _serviceProvider)
            : BuildRoleNavGroups();

        RenderTopNavButtons();
        _ = RefreshDatabaseStatusAsync();
    }

    private void BuildAdminTopNav()
    {
        int btnH = Math.Max(32, TextRenderer.MeasureText("Ág", UiHelper.ToolbarButtonFont).Height + 10);
        _adminTopNavPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = btnH + 10,
            BackColor = ThemeColors.RibbonLight,
            Padding = new Padding(4, 2, 4, 4)
        };
        UiHelper.AttachGradientBackground(
            _adminTopNavPanel,
            ThemeColors.RibbonLight,
            ThemeColors.StatusBarDark,
            ThemeColors.TopNavBackground);
        _adminTopNavPanel.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(ThemeColors.DarkBlue);
            e.Graphics.FillRectangle(brush, 0, _adminTopNavPanel.Height - 3, _adminTopNavPanel.Width, 3);
        };

        _adminTopBarFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 1, 8, 1)
        };
        _adminTopBarFlow.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, _adminTopBarFlow);
        _adminTopNavPanel.Controls.Add(_adminTopBarFlow);
    }

    private void BuildAdminSidebar()
    {
        _adminSidebarPanel = new Panel
        {
            Dock = DockStyle.Left,
            Width = 260,
            BackColor = Color.White,
            Padding = new Padding(0, 0, 3, 0)
        };
        _adminSidebarPanel.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(ThemeColors.DarkBlue);
            e.Graphics.FillRectangle(brush, _adminSidebarPanel.Width - 3, 0, 3, _adminSidebarPanel.Height);
        };

        _adminSidebarScrollPanel = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            BackColor = Color.White
        };

        _adminSidebarPanel.Controls.Add(_adminSidebarScrollPanel);
    }

    private void BuildAdminStatusBar()
    {
        _adminStatusStrip = new StatusStrip
        {
            Dock = DockStyle.Bottom,
            SizingGrip = true,
            BackColor = ThemeColors.StatusBarLight,
            ForeColor = ThemeColors.Text,
            Font = ClassicThemeHelper.BodyFont,
            Padding = new Padding(6, 2, 12, 2)
        };
        _adminStatusStrip.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.HeaderBorder, 2);
            e.Graphics.DrawLine(pen, 0, 1, _adminStatusStrip.Width, 1);
        };

        _adminStatusDb = new ToolStripStatusLabel("CSDL: Đang kiểm tra...")
        {
            Image = AppIcons.Status_DbOk,
            BorderSides = ToolStripStatusLabelBorderSides.Right,
            ForeColor = ThemeColors.Text
        };

        string displayName = string.IsNullOrWhiteSpace(_session?.FullName) ? "Chưa rõ" : _session.FullName;
        string username = string.IsNullOrWhiteSpace(_session?.Username) ? "-" : _session.Username;
        string roleName = string.IsNullOrWhiteSpace(_session?.RoleName) ? "Admin" : _session.RoleName;

        _adminStatusUser = new ToolStripStatusLabel($"Người dùng: {displayName}")
        {
            Image = AppIcons.Status_User,
            BorderSides = ToolStripStatusLabelBorderSides.Right,
            ForeColor = ThemeColors.Text
        };

        _adminStatusAccount = new ToolStripStatusLabel($"Tài khoản: {username} ({roleName})")
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = ThemeColors.MutedText
        };

        _adminStatusDateTime = new ToolStripStatusLabel(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"))
        {
            Image = AppIcons.Status_Clock,
            BorderSides = ToolStripStatusLabelBorderSides.Left,
            ForeColor = ThemeColors.DarkBlue
        };

        _adminStatusStrip.Items.AddRange(new ToolStripItem[]
        {
            _adminStatusDb,
            _adminStatusUser,
            _adminStatusAccount,
            _adminStatusDateTime
        });
    }

    private void RenderTopNavButtons()
    {
        if (_adminTopBarFlow != null)
        {
            _adminTopBarFlow.Controls.Clear();

            Button MakeTopBtn(string text, Image? icon = null)
            {
                var b = new Button
                {
                    Text = text,
                    Image = icon,
                    AutoSize = false
                };
                UiHelper.StyleCompactToolbarButton(b);
                return b;
            }

            var btnHome = MakeTopBtn("Trang chủ", AppIcons.Top_Home);
            btnHome.Click += (_, _) => NavigateDefaultLandingPage();

            var controls = new List<Control> { btnHome };

            var btnSecurity = MakeTopBtn("Đổi mật khẩu", AppIcons.Top_Security);
            btnSecurity.Click += async (_, _) => await ShowChangeOwnPasswordDialogAsync();
            controls.Add(btnSecurity);

            var btnLogout = MakeTopBtn("Đăng xuất", AppIcons.Top_Logout);
            btnLogout.ForeColor = ThemeColors.Danger;
            btnLogout.FlatAppearance.MouseOverBackColor = ThemeColors.SoftDangerSurface;
            btnLogout.FlatAppearance.MouseDownBackColor = ThemeColors.LogoutBorder;
            btnLogout.Click += (_, _) =>
            {
                LogoutRequested = true;
                _session?.SignOut();
                Close();
            };
            controls.Add(btnLogout);

            _adminTopBarFlow.Controls.AddRange(controls.ToArray());
        }

        RenderAllSidebarGroups();
    }

    private void NavigateAdminDefault()
    {
        EnsureAdminClassicShell();
        if (_adminGroups.Count > 0 && _adminGroups[0].Items.Count > 0)
        {
            SelectAdminItem(_adminGroups[0].Items[0]);
        }
    }

    public void OpenInpatientTreatmentForAdmission(int admissionId)
    {
        if (admissionId <= 0) return;

        bool navigated = SelectNavByKey("doc-inpatient")
            || SelectNavByKey("nurse-inpatient-treatment")
            || SelectNavByKey("dept-inpatient-treatment");

        if (navigated && _currentPage is InpatientTreatmentPage treatmentPage)
        {
            _ = treatmentPage.SelectAdmissionAsync(admissionId);
        }
    }

    private bool SelectNavByKey(string key)
    {
        EnsureAdminClassicShell();
        foreach (AdminNavGroup group in _adminGroups)
        {
            foreach (AdminNavItem item in group.Items)
            {
                if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    SelectAdminItem(item);
                    return true;
                }
            }
        }
        return false;
    }

    private IReadOnlyList<AdminNavGroup> BuildRoleNavGroups()
    {
        if (string.Equals(_session?.RoleCode?.Trim(), RolePermissions.DepartmentHeadRole, StringComparison.OrdinalIgnoreCase))
        {
            return DepartmentHeadNavigation.BuildGroups(_session, _serviceProvider);
        }
        if (string.Equals(_session?.RoleCode?.Trim(), RolePermissions.DoctorRole, StringComparison.OrdinalIgnoreCase))
        {
            return DoctorNavigation.BuildGroups(_session, _serviceProvider);
        }
        if (string.Equals(_session?.RoleCode?.Trim(), RolePermissions.NurseRole, StringComparison.OrdinalIgnoreCase)
            || string.Equals(_session?.RoleCode?.Trim(), RolePermissions.CashierRole, StringComparison.OrdinalIgnoreCase))
        {
            return NurseNavigation.BuildGroups(_session, _serviceProvider);
        }
        return Array.Empty<AdminNavGroup>();
    }

    private void RenderAllSidebarGroups()
    {
        if (_adminSidebarScrollPanel == null)
        {
            return;
        }

        _adminSidebarScrollPanel.SuspendLayout();
        _adminSidebarScrollPanel.Controls.Clear();
        _adminSidebarButtons.Clear();

        int headerHeight = Math.Max(36, TextRenderer.MeasureText("Ág", UiHelper.SidebarGroupFont).Height + 14);
        int maxTextWidth = 0;
        foreach (AdminNavGroup g in _adminGroups)
        {
            maxTextWidth = Math.Max(maxTextWidth, TextRenderer.MeasureText(g.Title, UiHelper.SidebarGroupFont).Width + 84);
            foreach (AdminNavItem item in g.Items)
            {
                maxTextWidth = Math.Max(maxTextWidth, TextRenderer.MeasureText(item.Title, UiHelper.SidebarItemBoldFont).Width + 84);
            }
        }
        if (_adminSidebarPanel != null)
        {
            _adminSidebarPanel.Width = Math.Max(268, maxTextWidth + 16);
        }

        var groupEntries = new List<(Button Header, Panel Items)>();

        void FitGroupsWithoutScroll(Panel? keepExpanded = null)
        {
            int avail = _adminSidebarScrollPanel.ClientSize.Height;
            if (avail <= 0) return;

            static int ItemsHeight(Panel pnl)
            {
                if (!pnl.Visible) return 0;
                int h = pnl.Padding.Vertical;
                foreach (Control c in pnl.Controls) h += c.Height;
                return h;
            }

            int TotalHeight() => groupEntries.Sum(x => x.Header.Height + ItemsHeight(x.Items));

            for (int i = groupEntries.Count - 1; i >= 0 && TotalHeight() > avail; i--)
            {
                var (hdr, pnl) = groupEntries[i];
                if (!pnl.Visible || ReferenceEquals(pnl, keepExpanded)) continue;
                bool hasActive = _activeAdminItem != null && pnl.Controls.OfType<Button>().Any(b => ReferenceEquals(b.Tag, _activeAdminItem));
                if (hasActive) continue;
                pnl.Visible = false;
                hdr.Invalidate();
            }
            for (int i = groupEntries.Count - 1; i >= 0 && TotalHeight() > avail; i--)
            {
                var (hdr, pnl) = groupEntries[i];
                if (!pnl.Visible || ReferenceEquals(pnl, keepExpanded)) continue;
                pnl.Visible = false;
                hdr.Invalidate();
            }
        }

        // Dock.Top xếp từ dưới lên nên duyệt ngược để nhóm đầu tiên nằm trên cùng
        for (int gIdx = _adminGroups.Count - 1; gIdx >= 0; gIdx--)
        {
            AdminNavGroup group = _adminGroups[gIdx];

            var itemsPanel = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(0, 4, 0, 6),
                BackColor = Color.White
            };

            for (int i = group.Items.Count - 1; i >= 0; i--)
            {
                AdminNavItem item = group.Items[i];
                var btn = new Button
                {
                    Margin = new Padding(0),
                    Tag = item
                };
                UiHelper.ConfigureSidebarButton(btn, item.Title, item.Icon);
                btn.Click += (_, _) => SelectAdminItem(item);
                _adminSidebarButtons.Add(btn);
                itemsPanel.Controls.Add(btn);
            }

            var headerBtn = new Button
            {
                Dock = DockStyle.Top,
                Height = headerHeight,
                Text = group.Title,
                Font = UiHelper.SidebarGroupFont,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Margin = new Padding(0),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            headerBtn.FlatAppearance.BorderSize = 0;
            UiHelper.ConfigureSidebarGroupHeader(headerBtn, group.Icon, () => itemsPanel.Visible);
            headerBtn.Click += (_, _) =>
            {
                itemsPanel.Visible = !itemsPanel.Visible;
                if (itemsPanel.Visible) FitGroupsWithoutScroll(itemsPanel);
                headerBtn.Invalidate();
            };

            groupEntries.Insert(0, (headerBtn, itemsPanel));
            _adminSidebarScrollPanel.Controls.Add(itemsPanel);
            _adminSidebarScrollPanel.Controls.Add(headerBtn);
        }

        _adminSidebarScrollPanel.SizeChanged += (_, _) => FitGroupsWithoutScroll();
        _adminSidebarScrollPanel.ResumeLayout();
        FitGroupsWithoutScroll();
    }

    private void SelectAdminItem(AdminNavItem item)
    {
        _activeAdminItem = item;
        foreach (Button btn in _adminSidebarButtons)
        {
            bool isActive = ReferenceEquals(btn.Tag, item);
            UiHelper.ApplySidebarButtonState(btn, isActive);
        }

        Text = $"Hệ thống quản lý phòng khám - {item.Title}";

        var nextScope = _serviceProvider?.CreateScope();
        var page = item.CreatePage(nextScope?.ServiceProvider ?? _serviceProvider);
        ShowPage(page);

        var prevScope = _currentPageScope;
        _currentPageScope = nextScope;
        if (prevScope != null)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(3000);
                    prevScope.Dispose();
                }
                catch
                {
                    // Ignore if already disposed or an in-flight read finished late.
                }
            });
        }
    }

    private async Task RefreshDatabaseStatusAsync()
    {
        if (_adminStatusDb == null)
        {
            return;
        }

        try
        {
            using var scope = _serviceProvider?.CreateScope();
            var db = scope?.ServiceProvider.GetService<AppDbContext>();
            if (db == null)
            {
                _adminStatusDb.Text = "CSDL: Không có DbContext";
                _adminStatusDb.Image = AppIcons.Status_DbErr;
                return;
            }

            bool ok = await db.Database.CanConnectAsync();
            _adminStatusDb.Text = ok ? "CSDL: Đã kết nối" : "CSDL: Mất kết nối";
            _adminStatusDb.Image = ok ? AppIcons.Status_DbOk : AppIcons.Status_DbErr;
        }
        catch
        {
            _adminStatusDb.Text = "CSDL: Lỗi kết nối";
            _adminStatusDb.Image = AppIcons.Status_DbErr;
        }
    }

    private async Task ShowChangeOwnPasswordDialogAsync()
    {
        var staffService = _serviceProvider?.GetService<HIS.BLL.Services.IStaffService>();
        if (staffService == null || _session?.User == null)
        {
            MessageBox.Show(this, "Không xác định được tài khoản đang đăng nhập.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Đổi mật khẩu ({_session.Username})",
            ClientSize = new Size(380, 165),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = UiHelper.BodyFont
        };

        var txtPass = new TextBox { Left = 20, Top = 42, Width = 340, UseSystemPasswordChar = true };
        var txtConfirm = new TextBox { Left = 20, Top = 82, Width = 340, UseSystemPasswordChar = true, PlaceholderText = "Nhập lại mật khẩu mới" };
        var btnOk = new Button { Text = "Lưu", Left = 175, Top = 118, DialogResult = DialogResult.OK };
        var btnCancel = new Button { Text = "Hủy", Left = 272, Top = 118, DialogResult = DialogResult.Cancel };
        UiHelper.ApplyButtonStyle(btnOk, ClassicButtonVariant.Primary, height: 32, minWidth: 88);
        UiHelper.ApplyButtonStyle(btnCancel, ClassicButtonVariant.Default, height: 32, minWidth: 88);

        btnOk.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtPass.Text) || txtPass.Text.Length < 4)
            {
                MessageBox.Show(dlg, "Mật khẩu mới phải có ít nhất 4 ký tự.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dlg.DialogResult = DialogResult.None;
                return;
            }
            if (txtPass.Text != txtConfirm.Text)
            {
                MessageBox.Show(dlg, "Mật khẩu nhập lại không khớp.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dlg.DialogResult = DialogResult.None;
            }
        };

        dlg.Controls.AddRange(new Control[]
        {
            new Label { Text = "Mật khẩu mới:", Left = 20, Top = 18, AutoSize = true },
            txtPass, txtConfirm, btnOk, btnCancel
        });
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var all = await staffService.GetStaffAsync();
            var me = all.FirstOrDefault(x => x.Id == _session.User.AccountId);
            var roles = await staffService.GetRolesAsync();
            var role = roles.FirstOrDefault(r => string.Equals(r.Code, me?.RoleCode ?? _session.RoleCode, StringComparison.OrdinalIgnoreCase));
            if (me == null || role == null)
            {
                MessageBox.Show(this, "Không tìm thấy thông tin tài khoản hiện tại.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            await staffService.UpdateStaffAsync(me.Id, txtPass.Text, me.FullName, role.Id, me.IsActive);
            MessageBox.Show(this, "Đổi mật khẩu thành công.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi đổi mật khẩu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
