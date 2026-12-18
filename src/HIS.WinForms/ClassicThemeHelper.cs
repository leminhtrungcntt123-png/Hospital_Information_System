using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms;

/// <summary>
/// Wrapper tương thích ngược; ủy quyền toàn bộ cho UiHelper và DataGridViewHelper.
/// </summary>
public static class ClassicThemeHelper
{
    public static Font BodyFont => UiHelper.BodyFont;
    public static Font BodyBoldFont => UiHelper.BodyBoldFont;
    public static Font GroupHeaderFont => UiHelper.GroupHeaderFont;
    public static Font TitleFont => UiHelper.TitleFont;

    public static void ApplyGridStyle(DataGridView grid) => DataGridViewHelper.ConfigureGrid(grid);

    public static void ApplyButtonStyle(
        Button btn,
        ClassicButtonVariant variant = ClassicButtonVariant.Default,
        Image? icon = null,
        int height = 34) => UiHelper.ApplyButtonStyle(btn, variant, icon, height);

    public static void AttachPanelBorder(Control control, Color borderColor, int thickness = 1)
        => UiHelper.AttachPanelBorder(control, borderColor, thickness);

    public static void AttachGradientBackground(Control control, Color topColor, Color bottomColor, Color? bottomBorderColor = null)
        => UiHelper.AttachGradientBackground(control, topColor, bottomColor, bottomBorderColor);
}
