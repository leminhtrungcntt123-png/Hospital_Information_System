using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HIS.WinForms;

public enum ClassicButtonVariant
{
    Default,
    Primary,
    Success,
    Danger,
    Warning
}

/// <summary>
/// Hàm dùng chung căn chỉnh Button, Panel, Font và Gradient theo phong cách DevExpress Classic.
/// </summary>
public static class UiHelper
{
    public static readonly Font BodyFont = new("Segoe UI", 10.5F, FontStyle.Regular);
    public static readonly Font BodyBoldFont = new("Segoe UI", 11F, FontStyle.Bold);
    public static readonly Font SidebarFont = new("Segoe UI", 10.5F, FontStyle.Regular);
    public static readonly Font SidebarBoldFont = new("Segoe UI", 10.5F, FontStyle.Bold);
    public static readonly Font TopNavFont = new("Segoe UI", 10.5F, FontStyle.Bold);
    public static readonly Font GroupHeaderFont = new("Segoe UI", 11F, FontStyle.Bold);
    public static readonly Font SectionHeaderFont = new("Segoe UI", 11.5F, FontStyle.Bold);
    public static readonly Font TitleFont = new("Segoe UI", 12F, FontStyle.Bold);

    private static readonly ConditionalWeakTable<Control, BorderInfo> _borders = new();
    private static readonly ConditionalWeakTable<Control, GradientInfo> _gradients = new();

    private sealed record BorderInfo(Color Color, int Thickness);
    private sealed record GradientInfo(Color TopColor, Color BottomColor, Color? BottomBorderColor);

    public static void ApplyButtonStyle(
        Button btn,
        ClassicButtonVariant variant = ClassicButtonVariant.Default,
        Image? icon = null,
        int height = 36,
        int minWidth = 0)
    {
        btn.UseMnemonic = false;
        btn.FlatStyle = FlatStyle.Flat;
        btn.UseVisualStyleBackColor = false;
        btn.Cursor = Cursors.Hand;
        btn.Font = BodyBoldFont;
        btn.Height = Math.Max(height, TextRenderer.MeasureText("Ág", btn.Font).Height + 14);
        btn.Padding = new Padding(10, 0, 10, 0);
        btn.Margin = new Padding(0, 2, 6, 2);
        btn.Text = btn.Text.TrimStart();
        btn.TextAlign = ContentAlignment.MiddleCenter;

        // Unified button style: light blue fill, dark blue text, classic border, and icon.
        btn.BackColor = ThemeColors.GridHeaderBackground;
        btn.ForeColor = ThemeColors.DarkBlue;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = ThemeColors.GridBorder;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.RibbonLight;
        btn.FlatAppearance.MouseDownBackColor = ThemeColors.RibbonDark;

        icon ??= ResolveButtonIcon(btn.Text, variant);
        if (icon != null)
        {
            btn.Image = ResizeIcon(icon, 18);
            btn.ImageAlign = ContentAlignment.MiddleLeft;
            btn.TextAlign = ContentAlignment.MiddleLeft;
            btn.TextImageRelation = TextImageRelation.ImageBeforeText;
        }
        else
        {
            btn.Image = null;
        }

        int textW = TextRenderer.MeasureText(btn.Text, btn.Font).Width;
        int iconExtra = icon != null ? 28 : 0;
        int desiredW = Math.Max(minWidth, textW + btn.Padding.Horizontal + 18 + iconExtra);
        if (btn.Width < desiredW)
            btn.Width = desiredW;
    }

    private static Image? ResolveButtonIcon(string text, ClassicButtonVariant variant)
    {
        if (text.Contains("Làm mới", StringComparison.OrdinalIgnoreCase) || text.Contains("Tải lại", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Refresh;
        if (text.Contains("Tìm", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Search;
        if (text.Contains("Xóa", StringComparison.OrdinalIgnoreCase) || text.Contains("Xoá", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Delete;
        if (text.Contains("Hủy", StringComparison.OrdinalIgnoreCase) || text.Contains("Huỷ", StringComparison.OrdinalIgnoreCase) || text.Contains("Từ chối", StringComparison.OrdinalIgnoreCase) || text.Contains("Không thực hiện", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Reject;
        if (text.Contains("Đóng", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Close;
        if (text.Contains("Lưu", StringComparison.OrdinalIgnoreCase) || text.Contains("Cập nhật", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Save;
        if (text.Contains("Thêm", StringComparison.OrdinalIgnoreCase) || text.Contains("Tạo", StringComparison.OrdinalIgnoreCase) || text.Contains("Mở ca", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Add;
        if (text.Contains("Sửa", StringComparison.OrdinalIgnoreCase) || text.Contains("Chỉnh", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Edit;
        if (text.Contains("In ", StringComparison.OrdinalIgnoreCase) || text.Contains("Xuất", StringComparison.OrdinalIgnoreCase) || text.Contains("PDF", StringComparison.OrdinalIgnoreCase) || text.Contains("CSV", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Export;
        if (text.Contains("Xem", StringComparison.OrdinalIgnoreCase) || text.Contains("Mở", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_View;
        if (text.Contains("Khóa", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Lock;
        if (text.Contains("Lọc", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Filter;
        if (text.Contains("Xác nhận", StringComparison.OrdinalIgnoreCase) || text.Contains("Duyệt", StringComparison.OrdinalIgnoreCase) || text.Contains("Hoàn tất", StringComparison.OrdinalIgnoreCase) || text.Contains("Tiếp nhận", StringComparison.OrdinalIgnoreCase) || text.Contains("Chốt", StringComparison.OrdinalIgnoreCase) || text.Equals("OK", StringComparison.OrdinalIgnoreCase)) return AppIcons.Act_Approve;
        return variant switch
        {
            ClassicButtonVariant.Success => AppIcons.Act_Approve,
            ClassicButtonVariant.Danger => AppIcons.Act_Reject,
            ClassicButtonVariant.Warning => AppIcons.Status_Warning,
            _ => null
        };
    }

    public static void ExportGridToCsv(DataGridView grid, string defaultFileName, IWin32Window owner)
    {
        var visibleCols = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToList();
        if (visibleCols.Count == 0 || grid.Rows.Count == 0)
        {
            MessageBox.Show(owner, "Không có dữ liệu để xuất.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "Excel CSV (*.csv)|*.csv|All files (*.*)|*.*",
            FileName = $"{defaultFileName}-{DateTime.Now:yyyyMMdd-HHmm}.csv"
        };
        if (sfd.ShowDialog(owner) != DialogResult.OK) return;

        static string Esc(object? val)
        {
            string s = Convert.ToString(val) ?? string.Empty;
            return s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
                ? $"\"{s.Replace("\"", "\"\"")}\""
                : s;
        }

        var lines = new List<string>(grid.Rows.Count + 1)
        {
            string.Join(",", visibleCols.Select(c => Esc(c.HeaderText)))
        };
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.IsNewRow) continue;
            lines.Add(string.Join(",", visibleCols.Select(c => Esc(row.Cells[c.Index].Value))));
        }

        System.IO.File.WriteAllLines(sfd.FileName, lines, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        MessageBox.Show(owner, "Xuất file Excel (CSV) thành công.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public static Image? ResizeIcon(Image? icon, int size)
    {
        if (icon is null) return null;
        if (icon.Width == size && icon.Height == size) return icon;

        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(icon, 0, 0, size, size);
        return bmp;
    }

    public static Image? PrepareTopNavIcon(Image? icon, int size = 42, int bottomGap = 4, Color? tint = null)
    {
        var resized = ResizeIcon(icon, size);
        if (resized is null) return null;

        var bmp = new Bitmap(size, size + bottomGap);
        using var src = new Bitmap(resized);
        if (tint is Color c)
        {
            for (int y = 0; y < src.Height; y++)
            {
                for (int x = 0; x < src.Width; x++)
                {
                    Color p = src.GetPixel(x, y);
                    if (p.A > 0)
                    {
                        bmp.SetPixel(x, y, Color.FromArgb(p.A, c.R, c.G, c.B));
                    }
                }
            }
        }
        else
        {
            using var g = Graphics.FromImage(bmp);
            g.DrawImage(src, 0, 0, size, size);
        }

        return bmp;
    }

    public static void ConfigureTopNavButton(Button btn, string text, Image? icon, Padding? margin = null)
    {
        btn.UseMnemonic = false;
        btn.FlatStyle = FlatStyle.Flat;
        btn.UseVisualStyleBackColor = false;
        btn.Cursor = Cursors.Hand;
        btn.Font = TopNavFont;
        btn.Image = icon != null ? ResizeIcon(icon, 16) : null;
        btn.ImageAlign = ContentAlignment.MiddleLeft;
        btn.TextImageRelation = TextImageRelation.ImageBeforeText;
        btn.Text = text;
        btn.TextAlign = ContentAlignment.MiddleCenter;
        btn.Padding = new Padding(8, 4, 8, 4);
        btn.Margin = margin ?? new Padding(3, 2, 3, 2);
        btn.Dock = DockStyle.Fill;
        btn.AutoSize = false;
        btn.AutoEllipsis = false;
    }

    internal static readonly Font SidebarItemFont = new("Segoe UI", 10F, FontStyle.Regular);
    internal static readonly Font SidebarItemBoldFont = new("Segoe UI", 10F, FontStyle.Bold);
    internal static readonly Font SidebarGroupFont = new("Segoe UI", 10.5F, FontStyle.Bold);
    private static readonly Color SidebarDividerBlue = Color.FromArgb(206, 224, 244);

    public static void ConfigureSidebarButton(Button btn, string text, Image? icon)
    {
        btn.UseMnemonic = false;
        btn.FlatStyle = FlatStyle.Flat;
        btn.UseVisualStyleBackColor = false;
        btn.Cursor = Cursors.Hand;
        btn.Font = SidebarItemFont;
        btn.Image = icon != null ? ResizeIcon(icon, 19) : null;
        btn.ImageAlign = ContentAlignment.MiddleLeft;
        btn.TextImageRelation = TextImageRelation.ImageBeforeText;
        btn.Text = icon != null ? $"   {text}" : text;
        btn.TextAlign = ContentAlignment.MiddleLeft;
        btn.Padding = icon != null ? new Padding(16, 0, 12, 0) : new Padding(44, 0, 12, 0);
        btn.Height = Math.Max(34, TextRenderer.MeasureText("Ág", SidebarItemFont).Height + 12);
        btn.Dock = DockStyle.Top;
        btn.AutoEllipsis = false;
        btn.Paint += (_, e) =>
        {
            if (btn.FlatAppearance.BorderSize == 0)
            {
                using var pen = new Pen(SidebarDividerBlue, 1);
                e.Graphics.DrawLine(pen, 0, btn.Height - 1, btn.Width, btn.Height - 1);
            }
        };
        ApplySidebarButtonState(btn, isActive: false);
    }

    public static void ApplySidebarButtonState(Button btn, bool isActive)
    {
        btn.Font = isActive ? SidebarItemBoldFont : SidebarItemFont;
        btn.BackColor = isActive ? ThemeColors.SidebarSelected : Color.White;
        btn.ForeColor = isActive ? ThemeColors.SidebarSelectedText : Color.FromArgb(26, 34, 46);
        btn.FlatAppearance.BorderSize = isActive ? 1 : 0;
        btn.FlatAppearance.BorderColor = ThemeColors.SidebarSelectedBorder;
        btn.FlatAppearance.MouseOverBackColor = isActive ? ThemeColors.SidebarSelected : ThemeColors.SidebarHover;
        btn.FlatAppearance.MouseDownBackColor = ThemeColors.SidebarSelected;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComboBox, object?> _comboDropDownHooked = new();

    private static void EnsureComboBoxWidth(ComboBox cb)
    {
        int MeasureMaxItemWidth()
        {
            int maxW = 0;
            foreach (var item in cb.Items)
            {
                string? s = cb.GetItemText(item);
                if (!string.IsNullOrEmpty(s))
                    maxW = Math.Max(maxW, TextRenderer.MeasureText(s, cb.Font).Width);
            }
            return maxW;
        }

        int initialMax = MeasureMaxItemWidth();
        if (initialMax > 0)
            cb.Width = Math.Max(cb.Width, Math.Min(320, initialMax + 34));

        if (!_comboDropDownHooked.TryGetValue(cb, out _))
        {
            _comboDropDownHooked.Add(cb, null);
            cb.DropDown += (_, _) =>
            {
                int maxW = MeasureMaxItemWidth();
                if (maxW > 0)
                    cb.DropDownWidth = Math.Max(cb.Width, Math.Min(480, maxW + 36));
            };
        }
    }

    public static void StyleInputControl(Control control)
    {
        switch (control)
        {
            case TextBox tb:
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.BackColor = tb.ReadOnly ? ThemeColors.ContentBackground : ThemeColors.PanelBackground;
                tb.ForeColor = ThemeColors.Text;
                tb.Font = BodyFont;
                if (tb.Dock == DockStyle.None)
                {
                    tb.Anchor = AnchorStyles.Left;
                    tb.Margin = new Padding(0, 4, 14, 4);
                }
                if (tb.ReadOnly) tb.TabStop = false;
                if (tb.Multiline)
                {
                    tb.WordWrap = true;
                    if (tb.ScrollBars == ScrollBars.None) tb.ScrollBars = ScrollBars.Vertical;
                }
                if (tb.Dock == DockStyle.None && !string.IsNullOrEmpty(tb.PlaceholderText))
                {
                    int needed = TextRenderer.MeasureText(tb.PlaceholderText, tb.Font).Width + 24;
                    if (tb.Width < needed) tb.Width = Math.Min(380, needed);
                }
                break;
            case ComboBox cb:
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = ThemeColors.PanelBackground;
                cb.ForeColor = ThemeColors.Text;
                cb.Font = BodyFont;
                if (cb.Dock == DockStyle.None)
                {
                    cb.Anchor = AnchorStyles.Left;
                    cb.Margin = new Padding(0, 4, 14, 4);
                    EnsureComboBoxWidth(cb);
                }
                cb.IntegralHeight = false;
                cb.MaxDropDownItems = 12;
                break;
            case DateTimePicker dtp:
                dtp.Font = BodyFont;
                dtp.CalendarTitleBackColor = ThemeColors.TopNavBackground;
                dtp.CalendarTitleForeColor = Color.White;
                dtp.CalendarTrailingForeColor = SystemColors.GrayText;
                dtp.CalendarMonthBackground = ThemeColors.PanelBackground;
                dtp.CalendarForeColor = ThemeColors.Text;
                if (dtp.Dock == DockStyle.None)
                {
                    dtp.Anchor = AnchorStyles.Left;
                    dtp.Margin = new Padding(0, 4, 14, 4);
                    if (dtp.Format == DateTimePickerFormat.Short && dtp.Width < 135)
                        dtp.Width = 135;
                }
                break;
            case Label lbl:
                if (lbl.Dock == DockStyle.None)
                {
                    lbl.Anchor = AnchorStyles.Left;
                    lbl.Margin = new Padding(2, 4, 6, 4);
                }
                break;
            case CheckBox chk:
                if (chk.Dock == DockStyle.None)
                {
                    chk.Anchor = AnchorStyles.Left;
                    chk.Margin = new Padding(2, 4, 14, 4);
                }
                break;
        }
    }

    public static void AttachInputBorders(Control container)
    {
        container.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.TopNavBackground, 2);
            foreach (Control c in container.Controls)
            {
                if (!c.Visible) continue;
                if (c is TextBox || c is ComboBox || c is DateTimePicker || c is NumericUpDown)
                {
                    e.Graphics.DrawRectangle(pen, c.Left - 1, c.Top - 1, c.Width + 2, c.Height + 2);
                }
            }
        };
    }

    public static void AttachPanelBorder(Control control, Color borderColor, int thickness = 1)
    {
        bool first = !_borders.TryGetValue(control, out _);
        _borders.AddOrUpdate(control, new BorderInfo(borderColor, thickness));
        if (!first)
        {
            control.Invalidate();
            return;
        }

        control.Paint += (_, e) =>
        {
            if (!_borders.TryGetValue(control, out var info)) return;
            using var pen = new Pen(info.Color, info.Thickness);
            if (info.Thickness > 1)
            {
                pen.Alignment = PenAlignment.Inset;
                e.Graphics.DrawRectangle(pen, 0, 0, control.Width - 1, control.Height - 1);
            }
            else
            {
                e.Graphics.DrawRectangle(pen, 0, 0, control.Width - 1, control.Height - 1);
            }
        };
        control.Resize += (_, _) => control.Invalidate();
    }

    public static void AttachGradientBackground(Control control, Color topColor, Color bottomColor, Color? bottomBorderColor = null)
    {
        bool first = !_gradients.TryGetValue(control, out _);
        _gradients.AddOrUpdate(control, new GradientInfo(topColor, bottomColor, bottomBorderColor));
        if (!first)
        {
            control.Invalidate();
            return;
        }

        control.Paint += (_, e) =>
        {
            if (control.Width <= 0 || control.Height <= 0) return;
            if (!_gradients.TryGetValue(control, out var info)) return;
            ThemeColors.PaintVerticalGradient(e.Graphics, control.ClientRectangle, info.TopColor, info.BottomColor);

            if (info.BottomBorderColor.HasValue)
            {
                using var pen = new Pen(info.BottomBorderColor.Value, 2);
                e.Graphics.DrawLine(pen, 0, control.Height - 1, control.Width, control.Height - 1);
            }
        };
        control.Resize += (_, _) => control.Invalidate();
    }

    public static void ConfigureSidebarGroupHeader(Button btn, Image? icon, Func<bool> isExpanded)
    {
        btn.Font = SidebarGroupFont;
        bool hovered = false;
        Image? scaledIcon = icon != null ? ResizeIcon(icon, 18) : null;
        btn.MouseEnter += (_, _) => { hovered = true; btn.Invalidate(); };
        btn.MouseLeave += (_, _) => { hovered = false; btn.Invalidate(); };
        btn.Paint += (_, e) =>
        {
            if (btn.Width <= 0 || btn.Height <= 0) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color top = hovered ? Color.FromArgb(210, 230, 250) : Color.FromArgb(224, 238, 252);
            Color bottom = hovered ? Color.FromArgb(168, 202, 240) : Color.FromArgb(186, 214, 244);
            ThemeColors.PaintVerticalGradient(g, btn.ClientRectangle, top, bottom);

            using (var borderPen = new Pen(Color.FromArgb(132, 176, 224), 1))
            {
                g.DrawRectangle(borderPen, 0, 0, btn.Width - 1, btn.Height - 1);
            }

            int leftX = 10;
            if (scaledIcon != null)
            {
                int iy = (btn.Height - scaledIcon.Height) / 2;
                g.DrawImage(scaledIcon, leftX, iy, scaledIcon.Width, scaledIcon.Height);
                leftX += scaledIcon.Width + 8;
            }

            const int badgeSize = 20;
            int badgeX = btn.Width - badgeSize - 10;
            int badgeY = (btn.Height - badgeSize) / 2;

            var textBounds = new Rectangle(leftX, 0, Math.Max(1, badgeX - leftX - 6), btn.Height);
            TextRenderer.DrawText(
                g,
                btn.Text,
                btn.Font,
                textBounds,
                Color.FromArgb(15, 34, 62),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // Nút vuông bo góc xanh bên phải với mũi tên trắng ▲/▼
            var badgeRect = new Rectangle(badgeX, badgeY, badgeSize, badgeSize);
            using (var path = CreateRoundedRect(badgeRect, 4))
            using (var badgeBrush = new LinearGradientBrush(
                badgeRect,
                Color.FromArgb(82, 162, 240),
                Color.FromArgb(30, 104, 190),
                LinearGradientMode.Vertical))
            using (var badgeBorder = new Pen(Color.FromArgb(24, 84, 158), 1))
            {
                g.FillPath(badgeBrush, path);
                g.DrawPath(badgeBorder, path);
            }

            bool expanded = isExpanded();
            int cx = badgeX + badgeSize / 2;
            int cy = badgeY + badgeSize / 2;
            Point[] arrow = expanded
                ? new[] { new Point(cx - 4, cy + 2), new Point(cx + 4, cy + 2), new Point(cx, cy - 3) }
                : new[] { new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3) };
            using var arrowBrush = new SolidBrush(Color.White);
            g.FillPolygon(arrowBrush, arrow);
        };
        btn.Resize += (_, _) => btn.Invalidate();
    }

    private static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void AttachGroupHeaderGradient(
        Button btn,
        Color topColor,
        Color bottomColor,
        Color hoverTop,
        Color hoverBottom,
        Color borderColor)
    {
        bool hovered = false;
        btn.MouseEnter += (_, _) => { hovered = true; btn.Invalidate(); };
        btn.MouseLeave += (_, _) => { hovered = false; btn.Invalidate(); };
        btn.Paint += (_, e) =>
        {
            if (btn.Width <= 0 || btn.Height <= 0) return;
            ThemeColors.PaintVerticalGradient(
                e.Graphics,
                btn.ClientRectangle,
                hovered ? hoverTop : topColor,
                hovered ? hoverBottom : bottomColor);
            using var pen = new Pen(borderColor, 2) { Alignment = PenAlignment.Inset };
            e.Graphics.DrawRectangle(pen, 0, 0, btn.Width, btn.Height);
            var textBounds = new Rectangle(btn.Padding.Left, 0, Math.Max(1, btn.Width - btn.Padding.Horizontal), btn.Height);
            TextRenderer.DrawText(
                e.Graphics,
                btn.Text,
                btn.Font,
                textBounds,
                btn.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        };
        btn.Resize += (_, _) => btn.Invalidate();
    }

    public static readonly Font ToolbarButtonFont = new("Segoe UI", 10F, FontStyle.Bold);

    public static void PaintCompactToolbarChrome(Graphics g, Control container)
    {
        if (container.Width <= 0 || container.Height <= 0) return;

        using (var gripPen = new Pen(Color.FromArgb(100, 134, 174), 1))
        using (var lightPen = new Pen(Color.FromArgb(236, 246, 255), 1))
        {
            int top = 5;
            int bottom = Math.Max(top + 4, container.Height - 6);
            g.DrawLine(gripPen, 4, top, 4, bottom);
            g.DrawLine(lightPen, 5, top, 5, bottom);
        }

        using var divPen = new Pen(Color.FromArgb(100, 134, 174), 1);
        using var divHighlight = new Pen(Color.FromArgb(236, 246, 255), 1);
        foreach (Control c in container.Controls)
        {
            if (c is not Button btn || !btn.Visible) continue;
            int x = btn.Right + 3;
            int y1 = btn.Top + 5;
            int y2 = btn.Bottom - 5;
            if (y2 > y1)
            {
                g.DrawLine(divPen, x, y1, x, y2);
                g.DrawLine(divHighlight, x + 1, y1, x + 1, y2);
            }
        }
    }

    public static void StyleCompactToolbarButton(Button btn, int iconSize = 19)
    {
        btn.UseMnemonic = false;
        btn.FlatStyle = FlatStyle.Flat;
        btn.UseVisualStyleBackColor = false;
        btn.BackColor = Color.Transparent;
        btn.ForeColor = ThemeColors.DarkBlue;
        btn.Font = ToolbarButtonFont;
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.SidebarHover;
        btn.FlatAppearance.MouseDownBackColor = ThemeColors.RibbonDark;
        btn.Height = Math.Max(34, TextRenderer.MeasureText("Ág", ToolbarButtonFont).Height + 12);
        btn.Padding = new Padding(10, 0, 10, 0);
        btn.Margin = new Padding(0, 2, 8, 2);
        btn.ImageAlign = ContentAlignment.MiddleLeft;
        btn.TextAlign = ContentAlignment.MiddleLeft;
        btn.TextImageRelation = TextImageRelation.ImageBeforeText;
        btn.Cursor = Cursors.Hand;

        if (btn.Image != null)
            btn.Image = ResizeIcon(btn.Image, iconSize);

        int textW = TextRenderer.MeasureText(btn.Text, btn.Font).Width;
        int iconW = btn.Image != null ? iconSize + 8 : 0;
        btn.Width = textW + iconW + btn.Padding.Horizontal + 24;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>
    /// Tô màu thanh tiêu đề Windows (chứa nút Minimize/Maximize/Close) theo màu xanh đậm chủ đạo trên Windows 11+.
    /// </summary>
    public static void ApplyDarkBlueTitleBar(Form form)
    {
        if (!form.IsHandleCreated) return;
        try
        {
            int captionColor = ColorTranslator.ToWin32(ThemeColors.DarkBlue);
            int textColor = ColorTranslator.ToWin32(Color.White);
            DwmSetWindowAttribute(form.Handle, 35, ref captionColor, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 36, ref textColor, sizeof(int));
        }
        catch
        {
            // Bỏ qua trên các phiên bản Windows không hỗ trợ DWMWA_CAPTION_COLOR
        }
    }
}
