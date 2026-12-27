using System.Drawing;
using System.Windows.Forms;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;
using HIS.WinForms.Pages.DepartmentHeadClassic;

namespace HIS.WinForms.Pages.NurseClassic;

/// <summary>
/// Tiện ích dùng chung cho các trang Classic của vai trò Điều dưỡng / Lễ tân.
/// </summary>
internal static class NursePageHelper
{
    public static Task RunExclusiveAsync(Control owner, SemaphoreSlim gate, Func<Task> action, Label? statusLabel = null)
        => DepartmentHeadPageHelper.RunExclusiveAsync(owner, gate, action, statusLabel);

    public static bool TryGetSelectedRowId(DataGridView grid, string columnName, out int id)
        => DepartmentHeadPageHelper.TryGetSelectedRowId(grid, columnName, out id);

    public static string FormatAppointmentStatus(int statusId) => (AppointmentStatusId)statusId switch
    {
        AppointmentStatusId.Pending => "Chờ xác nhận",
        AppointmentStatusId.Confirmed => "Đã xác nhận",
        AppointmentStatusId.CheckedIn => "Đã check-in (Chờ sinh hiệu)",
        AppointmentStatusId.ReadyForDoctor => "Sẵn sàng khám",
        AppointmentStatusId.Skipped => "Gọi nhỡ",
        AppointmentStatusId.InProgress => "Đang khám",
        AppointmentStatusId.Completed => "Đã hoàn thành",
        AppointmentStatusId.Cancelled => "Đã hủy",
        AppointmentStatusId.NoShow => "Vắng mặt",
        AppointmentStatusId.Expired => "Hết hạn",
        AppointmentStatusId.RescheduleRequired => "Cần đổi lịch",
        _ => $"#{statusId}"
    };

    public static string FormatInvoiceStatus(InvoiceStatus status) => status switch
    {
        InvoiceStatus.Unpaid => "Chưa thanh toán",
        InvoiceStatus.Paid => "Đã thanh toán",
        InvoiceStatus.PartiallyPaid => "Thanh toán một phần",
        _ => status.ToString()
    };

    public static (FlowLayoutPanel Toolbar, Panel Section) CreateCompactToolbar(TableLayoutPanel? rootForRelayout = null)
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 2, 6, 2),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(toolbar, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        toolbar.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, toolbar);
        toolbar.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn) UiHelper.StyleCompactToolbarButton(btn);
            else if (e.Control is Label lbl)
            {
                lbl.BackColor = Color.Transparent;
                lbl.Anchor = AnchorStyles.Left;
                lbl.Margin = new Padding(8, 4, 6, 4);
                lbl.UseMnemonic = false;
            }
        };

        var section = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 42,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 8),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(section, ThemeColors.TopNavGradientBottom, 2);
        section.Controls.Add(toolbar);
        toolbar.SizeChanged += (_, _) =>
        {
            section.Height = toolbar.Height + section.Padding.Vertical;
            rootForRelayout?.PerformLayout();
        };
        return (toolbar, section);
    }

    public static Panel CreateStatCard(string title, Image? icon, Color accent, out Label valueLabel)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MinimumSize = new Size(0, 104),
            Margin = new Padding(6),
            Padding = new Padding(12, 8, 12, 10),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.TopNavBackground, 3);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var pic = new PictureBox
        {
            Image = icon != null ? UiHelper.ResizeIcon(icon, 42) : null,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 8, 2)
        };
        var lblTitle = new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 2, 0, 4),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
            ForeColor = ThemeColors.MutedText,
            UseMnemonic = false
        };
        valueLabel = new Label
        {
            Text = "0",
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 20F, FontStyle.Bold),
            ForeColor = accent,
            UseMnemonic = false
        };

        layout.Controls.Add(pic, 0, 0);
        layout.SetRowSpan(pic, 2);
        layout.Controls.Add(lblTitle, 1, 0);
        layout.Controls.Add(valueLabel, 1, 1);

        card.Controls.Add(layout);
        return card;
    }

    public static Panel CreateStandaloneSection(string title, Control body)
    {
        var section = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(3),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicPageShell.AttachThickBorder(section, 3);

        int headerH = Math.Max(34, TextRenderer.MeasureText("Ág", ClassicThemeHelper.GroupHeaderFont).Height + 14);
        var headerHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = headerH,
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(headerHost, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.HeaderBorder);
        var headerLabel = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 0),
            UseMnemonic = false
        };
        headerHost.Controls.Add(headerLabel);

        section.Controls.Add(body);
        section.Controls.Add(headerHost);
        return section;
    }

    public static DataGridView CreateFramedClassicGrid(out Control gridHost, params GridColumnSpec[] specs)
    {
        var grid = ClassicPageShell.CreateClassicGrid();
        grid.BorderStyle = BorderStyle.FixedSingle;
        if (specs.Length > 0)
        {
            DataGridViewHelper.SetColumnSpecs(grid, specs);
            grid.SizeChanged += (_, _) => DataGridViewHelper.ApplySmartColumnSizing(grid);
        }

        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(8)
        };
        host.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(grid));
        gridHost = host;
        return grid;
    }

    public static Panel CreateAutoInfoBanner(out Label titleLabel, out Label metaLabel, out Label subLabel)
    {
        var box = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.RibbonLight,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };
        ClassicThemeHelper.AttachPanelBorder(box, ThemeColors.HeaderBorder, 1);

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        titleLabel = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Font = ClassicThemeHelper.BodyBoldFont,
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(0, 0, 0, 3),
            UseMnemonic = false
        };
        metaLabel = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Font = ClassicThemeHelper.BodyFont,
            ForeColor = ThemeColors.Text,
            Margin = new Padding(0, 0, 0, 3),
            UseMnemonic = false
        };
        subLabel = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            Font = ClassicThemeHelper.BodyFont,
            ForeColor = ThemeColors.MutedText,
            Margin = new Padding(0),
            UseMnemonic = false
        };

        tbl.Controls.Add(titleLabel, 0, 0);
        tbl.Controls.Add(metaLabel, 0, 1);
        tbl.Controls.Add(subLabel, 0, 2);
        box.Controls.Add(tbl);
        return box;
    }

    public static TableLayoutPanel CreateFooter(out Label recordCountLabel, out Label statusLabel)
    {
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            Padding = new Padding(0, 6, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        recordCountLabel = new Label
        {
            Text = "Tổng số: 0",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 4, 12, 4),
            UseMnemonic = false
        };
        statusLabel = new Label
        {
            Text = "Sẵn sàng",
            AutoSize = true,
            Font = ClassicThemeHelper.BodyFont,
            ForeColor = ThemeColors.MutedText,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(8, 4, 0, 4),
            UseMnemonic = false
        };
        footer.Controls.Add(recordCountLabel, 0, 0);
        footer.Controls.Add(statusLabel, 1, 0);
        return footer;
    }

    public static FlowLayoutPanel CreateFilterBar()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 8),
            BackColor = ThemeColors.PanelBackground
        };
        bar.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn)
            {
                btn.Anchor = AnchorStyles.Left;
                btn.Margin = new Padding(0, 4, 8, 4);
            }
            else if (e.Control is Label lbl)
            {
                lbl.Anchor = AnchorStyles.Left;
                lbl.Margin = new Padding(4, 4, 6, 4);
            }
            else if (e.Control != null)
            {
                UiHelper.StyleInputControl(e.Control);
                e.Control.Anchor = AnchorStyles.Left;
                e.Control.Margin = new Padding(0, 4, 14, 4);
            }
        };
        UiHelper.AttachInputBorders(bar);
        return bar;
    }

    public static TextBox CreateSearchTextBox(string placeholder, int width = 300)
    {
        var tb = new TextBox
        {
            Width = width,
            PlaceholderText = placeholder
        };
        UiHelper.StyleInputControl(tb);
        tb.Width = Math.Max(tb.Width, width);
        tb.Margin = new Padding(0, 4, 14, 4);
        return tb;
    }

    public static ComboBox CreateFilterComboBox(int width = 240)
    {
        var cb = new ComboBox
        {
            Width = width,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        UiHelper.StyleInputControl(cb);
        cb.Width = Math.Max(cb.Width, width);
        cb.Margin = new Padding(0, 4, 14, 4);
        return cb;
    }

    public static TextBox CreateEditorTextBox(string? placeholder = null, bool multiline = false, int height = 72)
    {
        var tb = new TextBox
        {
            Multiline = multiline,
            PlaceholderText = placeholder ?? string.Empty
        };
        if (multiline) tb.Height = height;
        UiHelper.StyleInputControl(tb);
        tb.Dock = DockStyle.Top;
        tb.MinimumSize = new Size(200, multiline ? height : 30);
        return tb;
    }

    public static ComboBox CreateEditorComboBox()
    {
        var cb = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        UiHelper.StyleInputControl(cb);
        cb.Dock = DockStyle.Top;
        cb.MinimumSize = new Size(200, 30);
        return cb;
    }

    public static Button CreateIconFilterButton(
        Image? icon,
        string tooltip,
        ClassicButtonVariant variant = ClassicButtonVariant.Primary,
        int width = 48,
        int height = 36,
        int iconSize = 28)
    {
        bool primary = variant == ClassicButtonVariant.Primary;
        var btn = new Button
        {
            Text = string.Empty,
            Image = UiHelper.ResizeIcon(icon, iconSize),
            ImageAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(0),
            Size = new Size(width, height),
            AutoSize = false,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            BackColor = primary ? ThemeColors.PrimaryBlue : ThemeColors.PanelBackground,
            ForeColor = primary ? Color.White : ThemeColors.DarkBlue,
            Cursor = Cursors.Hand,
            AccessibleName = tooltip,
            Margin = new Padding(0, 4, 14, 4)
        };
        btn.FlatAppearance.BorderColor = primary ? ThemeColors.DarkBlue : ThemeColors.TopNavBackground;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.MouseOverBackColor = primary ? ThemeColors.SecondaryBlue : ThemeColors.RibbonLight;
        btn.FlatAppearance.MouseDownBackColor = primary ? ThemeColors.DarkBlue : ThemeColors.StatusBarDark;
        var tip = new ToolTip();
        tip.SetToolTip(btn, tooltip);
        return btn;
    }
}
