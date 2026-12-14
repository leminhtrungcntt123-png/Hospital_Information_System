using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Options;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class BookingConfigPage : UserControl
{
    private readonly BookingOptions _defaults;

    private NumericUpDown _numHoldMinutes = null!;
    private NumericUpDown _numDaysAhead = null!;
    private NumericUpDown _numMaxAppointments = null!;
    private Label _lblStatus = null!;

    public BookingConfigPage(BookingOptions defaults)
    {
        _defaults = defaults;
        BuildLayout();
        RestoreDefaults();
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        ForeColor = ThemeColors.Text;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(16);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(14),
            BackColor = ThemeColors.PanelBackground
        };
        ClassicPageShell.AttachThickBorder(root, 1);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblTitle = new Label
        {
            Text = "Cấu hình đặt lịch",
            AutoSize = true,
            Font = ClassicThemeHelper.TitleFont,
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(0, 0, 0, 14)
        };
        root.Controls.Add(lblTitle, 0, 0);
        root.SetColumnSpan(lblTitle, 2);

        _numHoldMinutes = new NumericUpDown { Minimum = 1, Maximum = 120, Width = 120, Enabled = false };
        _numDaysAhead = new NumericUpDown { Minimum = 1, Maximum = 60, Width = 120, Enabled = false };
        _numMaxAppointments = new NumericUpDown { Minimum = 1, Maximum = 20, Width = 120, Enabled = false };

        AddFieldRow(root, 1, "Thời gian giữ slot (phút):", _numHoldMinutes);
        AddFieldRow(root, 2, "Số ngày sinh slot trước:", _numDaysAhead);
        AddFieldRow(root, 3, "Giới hạn lịch hẹn / tài khoản:", _numMaxAppointments);

        _lblStatus = new Label
        {
            Text = "Thông số đang đọc từ cấu hình hệ thống (appsettings.json) — chế độ chỉ xem.",
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = ThemeColors.MutedText,
            Margin = new Padding(0, 10, 0, 0)
        };
        root.Controls.Add(_lblStatus, 0, 4);
        root.SetColumnSpan(_lblStatus, 2);

        Controls.Add(root);
    }

    private static void AddFieldRow(TableLayoutPanel table, int row, string label, Control input)
    {
        table.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 10, 8)
        }, 0, row);
        input.Margin = new Padding(0, 4, 0, 4);
        table.Controls.Add(input, 1, row);
    }

    private void RestoreDefaults()
    {
        _numHoldMinutes.Value = Math.Clamp(_defaults.HoldMinutes, 1, 120);
        _numDaysAhead.Value = Math.Clamp(_defaults.SlotGenerationDaysAhead, 1, 60);
        _numMaxAppointments.Value = Math.Clamp(_defaults.MaxActiveAppointmentsPerAccount, 1, 20);
    }
}
