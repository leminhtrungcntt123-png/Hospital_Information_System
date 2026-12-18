using System.Drawing;
using System.Drawing.Drawing2D;

namespace HIS.WinForms;

/// <summary>
/// Bảng màu Windows Blue Classic chuẩn cho khu vực Admin.
/// </summary>
public static class ThemeColors
{
    public static readonly Color PrimaryBlue = Color.FromArgb(27, 110, 194);
    public static readonly Color SecondaryBlue = Color.FromArgb(62, 142, 218);
    public static readonly Color DarkBlue = Color.FromArgb(15, 58, 116);
    public static readonly Color TopNavGradientTop = Color.FromArgb(72, 138, 214);
    public static readonly Color TopNavGradientBottom = Color.FromArgb(26, 86, 162);
    public static readonly Color TopNavBackground = Color.FromArgb(46, 110, 188);
    public static readonly Color RibbonLight = Color.FromArgb(198, 224, 250);
    public static readonly Color RibbonDark = Color.FromArgb(146, 192, 240);
    public static readonly Color ContentBackground = Color.FromArgb(238, 242, 247);
    public static readonly Color SidebarBackground = Color.FromArgb(242, 244, 248);
    public static readonly Color PanelBackground = Color.White;
    public static readonly Color Border = Color.FromArgb(120, 128, 138);          // #78808A (xám đậm rõ nét)
    public static readonly Color HeaderBorder = Color.FromArgb(98, 106, 116);     // #626A74 (viền xám đậm cho header)
    public static readonly Color Divider = Color.FromArgb(158, 166, 176);         // #9EA6B0 (đường phân cách xám)
    public static readonly Color Text = Color.FromArgb(28, 38, 54);
    public static readonly Color MutedText = Color.FromArgb(88, 102, 122);

    // Màu trạng thái
    public static readonly Color Success = Color.FromArgb(24, 132, 82);
    public static readonly Color Warning = Color.FromArgb(214, 122, 18);
    public static readonly Color Danger = Color.FromArgb(198, 48, 58);
    public static readonly Color Information = Color.FromArgb(27, 110, 194);

    // Màu Top Navigation & Đăng xuất
    public static readonly Color TopNavText = Color.White;
    public static readonly Color TopNavButtonBackground = Color.FromArgb(36, 96, 172);
    public static readonly Color TopNavButtonBorder = Color.FromArgb(142, 188, 238);
    public static readonly Color TopNavHover = Color.FromArgb(86, 150, 224);
    public static readonly Color TopNavSelected = Color.FromArgb(255, 214, 153);
    public static readonly Color TopNavSelectedText = Color.FromArgb(115, 52, 0);
    public static readonly Color TopNavSelectedBorder = Color.FromArgb(224, 128, 32);
    public static readonly Color TopNavMouseDown = Color.FromArgb(22, 74, 142);
    public static readonly Color TopNavSeparator = Color.FromArgb(120, 172, 228);
    public static readonly Color LogoutBackground = Color.FromArgb(204, 52, 62);
    public static readonly Color LogoutBorder = Color.FromArgb(245, 165, 170);
    public static readonly Color LogoutText = Color.White;
    public static readonly Color LogoutHover = Color.FromArgb(224, 70, 80);

    // Màu Sidebar & StatusBar
    public static readonly Color SidebarText = Color.FromArgb(25, 42, 68);
    public static readonly Color SidebarItemBackground = Color.White;
    public static readonly Color SidebarSelected = Color.FromArgb(255, 214, 153);
    public static readonly Color SidebarSelectedText = Color.FromArgb(115, 52, 0);
    public static readonly Color SidebarSelectedBorder = Color.FromArgb(224, 128, 32);
    public static readonly Color SidebarHover = Color.FromArgb(224, 238, 253);
    public static readonly Color SidebarGroupHeaderLight = TopNavGradientTop;
    public static readonly Color SidebarGroupHeaderDark = TopNavGradientBottom;
    public static readonly Color SidebarGroupHeaderHover = TopNavHover;
    public static readonly Color StatusBarLight = Color.FromArgb(218, 233, 250);
    public static readonly Color StatusBarDark = Color.FromArgb(178, 208, 240);

    // Màu DataGridView
    public static readonly Color GridHeaderGradientTop = Color.FromArgb(228, 241, 253);
    public static readonly Color GridHeaderGradientBottom = Color.FromArgb(202, 225, 249);
    public static readonly Color GridHeaderBackground = Color.FromArgb(214, 233, 251);
    public static readonly Color GridHeaderText = Color.FromArgb(15, 58, 116);
    public static readonly Color GridHeaderBorder = Color.FromArgb(62, 122, 192);
    public static readonly Color GridRowBackground = Color.White;
    public static readonly Color GridAlternatingRow = Color.FromArgb(237, 244, 250);      // #EDF4FA
    public static readonly Color GridHoverRow = Color.FromArgb(255, 245, 220);            // #FFF5DC
    public static readonly Color GridSelectedRow = Color.FromArgb(255, 227, 163);         // #FFE3A3
    public static readonly Color GridSelectedRowText = Color.FromArgb(38, 55, 70);        // #263746
    public static readonly Color GridSelectedCellBorder = Color.FromArgb(229, 160, 68);   // #E5A044
    public static readonly Color GridBorder = Color.FromArgb(88, 142, 206);

    // Màu biểu đồ & bề mặt phụ
    public static readonly Color ChartPurple = Color.FromArgb(114, 81, 166);
    public static readonly Color SoftBlueSurface = Color.FromArgb(232, 242, 253);
    public static readonly Color SoftGreenSurface = Color.FromArgb(232, 246, 239);
    public static readonly Color SoftDangerSurface = Color.FromArgb(253, 236, 238);
    public static readonly Color SoftWarningSurface = Color.FromArgb(255, 244, 226);

    public static void PaintVerticalGradient(Graphics g, Rectangle bounds, Color topColor, Color bottomColor)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        if (topColor == bottomColor)
        {
            using var solid = new SolidBrush(topColor);
            g.FillRectangle(solid, bounds);
            return;
        }

        using var brush = new LinearGradientBrush(bounds, topColor, bottomColor, LinearGradientMode.Vertical);
        g.FillRectangle(brush, bounds);
    }
}
