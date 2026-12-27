using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using HIS.WinForms.Pages.DepartmentHeadClassic;

namespace HIS.WinForms.Pages.DoctorClassic;

/// <summary>
/// Tiện ích dùng chung cho các trang Classic của vai trò Bác sĩ.
/// </summary>
internal static class DoctorPageHelper
{
    public sealed record DoctorContext(int DoctorId, int DepartmentId, string FullName, string Specialty, string DepartmentName);

    /// <summary>
    /// Tra cứu thông tin bác sĩ và mã khoa từ mã tài khoản đang đăng nhập.
    /// </summary>
    public static async Task<DoctorContext?> ResolveDoctorContextAsync(
        IDoctorService? doctorService,
        IDepartmentHeadService? deptService,
        int actorId,
        IDepartmentService? departmentCatalog = null,
        CancellationToken ct = default)
    {
        if (doctorService == null || actorId <= 0) return null;

        var doctors = await doctorService.GetDoctorsAsync(ct);
        var doc = doctors.FirstOrDefault(d => d.AccountId == actorId);
        if (doc == null) return null;

        int deptId = 0;
        if (departmentCatalog != null)
        {
            var departments = await departmentCatalog.GetDepartmentsAsync(ct);
            deptId = departments.FirstOrDefault(d =>
                string.Equals(d.Name, doc.DepartmentName, StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
        }

        if (deptId <= 0 && deptService != null)
        {
            var periods = await deptService.GetSchedulingPeriodsAsync(null, ct);
            deptId = periods.FirstOrDefault(p =>
                p.DepartmentId.HasValue &&
                string.Equals(p.DepartmentName, doc.DepartmentName, StringComparison.OrdinalIgnoreCase))?.DepartmentId ?? 0;

            if (deptId <= 0)
            {
                try
                {
                    deptId = await deptService.ResolveDepartmentIdByAccountIdAsync(actorId, ct);
                }
                catch when (!ct.IsCancellationRequested)
                {
                    // Tài khoản bác sĩ thường không nằm trong bảng department_heads.
                }
            }
        }

        return new DoctorContext(doc.Id, deptId, doc.FullName, doc.Specialty, doc.DepartmentName);
    }

    public static Task RunExclusiveAsync(Control owner, SemaphoreSlim gate, Func<Task> action, Label? statusLabel = null)
        => DepartmentHeadPageHelper.RunExclusiveAsync(owner, gate, action, statusLabel);

    public static bool TryGetSelectedRowId(DataGridView grid, string columnName, out int id)
        => DepartmentHeadPageHelper.TryGetSelectedRowId(grid, columnName, out id);

    public static ClassicPageShell BuildListShell(
        string title,
        string subtitle,
        Control[] toolbarControls,
        Control[] filterControls,
        out DataGridView grid,
        out Label recordCountLabel,
        out Label statusLabel)
    {
        var shell = new ClassicPageShell(title, subtitle) { Dock = DockStyle.Fill };
        shell.ToolbarPanel.Controls.AddRange(toolbarControls);
        shell.FilterPanel.Controls.AddRange(filterControls);
        grid = shell.Grid;
        recordCountLabel = shell.RecordCountLabel;
        statusLabel = shell.ConnectionStatusLabel;
        return shell;
    }

    public sealed record DetailFieldSpec(string Label, string? Value, bool Multiline = false, int Height = 56);
    public sealed record DetailSectionSpec(string Title, Image? Icon, params DetailFieldSpec[] Fields);

    public static void ShowDetailDialog(
        IWin32Window owner,
        string title,
        string summaryText,
        Image? summaryIcon,
        params DetailSectionSpec[] sections)
    {
        var wa = owner is Control ownerCtrl
            ? Screen.FromControl(ownerCtrl).WorkingArea
            : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);

        using var dlg = new Form
        {
            Text = title,
            Size = new Size(Math.Min(1540, Math.Max(1240, wa.Width - 30)), Math.Min(920, Math.Max(780, wa.Height - 30))),
            MinimumSize = new Size(1160, 700),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MaximizeBox = true,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Regular)
        };
        UiHelper.ApplyDarkBlueTitleBar(dlg);

        var topAccent = new Panel
        {
            Dock = DockStyle.Top,
            Height = 5,
            BackColor = ThemeColors.TopNavBackground
        };

        var summaryHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = 62,
            Padding = new Padding(20, 12, 20, 4),
            BackColor = ThemeColors.ContentBackground
        };
        var summaryBar = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 4, 14, 4),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(summaryBar, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom);
        ClassicThemeHelper.AttachPanelBorder(summaryBar, ThemeColors.PrimaryBlue, 2);
        var summaryLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30F));
        summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        summaryLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        summaryLayout.Controls.Add(new PictureBox
        {
            Image = summaryIcon != null ? UiHelper.ResizeIcon(summaryIcon, 20) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        }, 0, 0);
        summaryLayout.Controls.Add(new Label
        {
            Text = summaryText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            UseMnemonic = false
        }, 1, 0);
        summaryBar.Controls.Add(summaryLayout);
        summaryHost.Controls.Add(summaryBar);

        int cols = Math.Max(1, Math.Min(2, sections.Length));
        int rows = (sections.Length + cols - 1) / cols;
        var mainSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = cols,
            RowCount = rows,
            Padding = new Padding(12, 8, 12, 12),
            BackColor = ThemeColors.ContentBackground
        };
        for (int c = 0; c < cols; c++)
            mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / cols));
        for (int r = 0; r < rows; r++)
            mainSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / rows));

        for (int s = 0; s < sections.Length; s++)
        {
            var sec = sections[s];
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2),
                Margin = new Padding(8),
                BackColor = ThemeColors.PanelBackground
            };
            ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

            var hdr = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = ThemeColors.GridHeaderBackground };
            UiHelper.AttachGradientBackground(hdr, ThemeColors.GridHeaderGradientTop, ThemeColors.GridHeaderGradientBottom, ThemeColors.PrimaryBlue);
            var hdrLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Padding = new Padding(12, 0, 12, 0)
            };
            hdrLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
            hdrLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            hdrLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            hdrLayout.Controls.Add(new PictureBox
            {
                Image = sec.Icon != null ? UiHelper.ResizeIcon(sec.Icon, 20) : null,
                SizeMode = PictureBoxSizeMode.CenterImage,
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            }, 0, 0);
            hdrLayout.Controls.Add(new Label
            {
                Text = sec.Title,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            }, 1, 0);
            hdr.Controls.Add(hdrLayout);

            var gridHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(20, 18, 20, 16),
                BackColor = ThemeColors.PanelBackground
            };
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = sec.Fields.Length
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 225F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            for (int i = 0; i < sec.Fields.Length; i++)
            {
                var f = sec.Fields[i];
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                grid.Controls.Add(new Label
                {
                    Text = f.Label,
                    AutoSize = true,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left,
                    Margin = new Padding(0, 10, 14, 8),
                    Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                    ForeColor = ThemeColors.DarkBlue,
                    UseMnemonic = false
                }, 0, i);

                var tb = new TextBox
                {
                    ReadOnly = true,
                    Multiline = f.Multiline,
                    Height = f.Multiline ? f.Height : 32,
                    Text = string.IsNullOrWhiteSpace(f.Value) ? "-" : f.Value.Trim(),
                    TabStop = false
                };
                if (f.Multiline) tb.ScrollBars = ScrollBars.Vertical;
                UiHelper.StyleInputControl(tb);
                tb.BackColor = Color.White;
                tb.ForeColor = ThemeColors.Text;
                tb.Dock = DockStyle.Fill;
                tb.Font = new Font("Segoe UI", 10.5F);
                tb.Margin = new Padding(4, 7, 4, 14);
                grid.Controls.Add(tb, 1, i);
            }

            UiHelper.AttachInputBorders(grid);
            gridHost.Controls.Add(grid);
            card.Controls.Add(gridHost);
            card.Controls.Add(hdr);
            gridHost.BringToFront();
            mainSplit.Controls.Add(card, s % cols, s / cols);
        }

        var btnBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            Padding = new Padding(20, 11, 20, 11),
            BackColor = ThemeColors.PanelBackground
        };
        btnBar.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Border, 1);
            e.Graphics.DrawLine(pen, 0, 0, btnBar.Width, 0);
        };
        var btnClose = ClassicPageShell.CreateClassicButton("Đóng", 115, ClassicButtonVariant.Default, AppIcons.Act_Close);
        btnClose.Dock = DockStyle.Right;
        btnClose.DialogResult = DialogResult.Cancel;
        btnBar.Controls.Add(btnClose);

        dlg.AcceptButton = btnClose;
        dlg.CancelButton = btnClose;

        dlg.Controls.Add(mainSplit);
        dlg.Controls.Add(summaryHost);
        dlg.Controls.Add(topAccent);
        dlg.Controls.Add(btnBar);
        mainSplit.BringToFront();

        dlg.ShowDialog(owner);
    }
}
