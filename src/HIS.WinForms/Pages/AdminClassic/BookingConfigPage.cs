using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.Options;

namespace HIS.WinForms.Pages.AdminClassic;

public sealed class BookingConfigPage : UserControl
{
    private readonly BookingOptions _defaults;
    private Label _lblStatus = null!;

    public BookingConfigPage(BookingOptions defaults)
    {
        _defaults = defaults;
        BuildLayout();
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        ForeColor = ThemeColors.Text;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(0);
        AutoScroll = false;

        var scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            AutoScrollMargin = new Size(0, 16),
            Padding = new Padding(16),
            BackColor = ThemeColors.ContentBackground
        };

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = ThemeColors.ContentBackground
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Card 1: Cấu hình Đặt lịch & Cổng Bệnh nhân (HIS-29)
        var bookingCard = CreateSectionCard("Cấu hình Đặt lịch & Cổng Bệnh nhân (HIS-29)");
        var tblBooking = CreateParamsTable();
        AddValueRow(tblBooking, 0, "Thời gian giữ slot tạm (HoldMinutes):", $"{_defaults.HoldMinutes} phút");
        AddValueRow(tblBooking, 1, "Số ngày sinh slot trước:", $"{_defaults.SlotGenerationDaysAhead} ngày");
        AddValueRow(tblBooking, 2, "Công suất mặc định mỗi khung 30 phút:", $"{_defaults.DefaultSlotCapacity} chỗ / slot");
        AddValueRow(tblBooking, 3, "Tỷ lệ hạn mức đặt trước Online (Nhánh A):", $"{_defaults.OnlineQuotaPercent}% / ca (chừa {100 - _defaults.OnlineQuotaPercent}% cho Nhánh B)");
        AddValueRow(tblBooking, 4, "Giới hạn lịch hẹn hiệu lực / tài khoản:", $"{_defaults.MaxActiveAppointmentsPerAccount} lịch");
        AddValueRow(tblBooking, 5, "Thời hạn hủy lịch trước giờ khám:", $"≥ {_defaults.CancelCutoffMinutes} phút");
        AddValueRow(tblBooking, 6, "Thời hạn đổi lịch trước giờ khám:", $"≥ {_defaults.RescheduleCutoffMinutes} phút");
        AddValueRow(tblBooking, 7, "Số lần đổi lịch tối đa / lịch hẹn:", $"{_defaults.MaxReschedulesPerAppointment} lần");
        AddValueRow(tblBooking, 8, "Ngưỡng chặn đặt Online khi No-show:", $"{_defaults.MaxNoShowsBeforeBlock} lần trong {_defaults.NoShowWindowDays} ngày");
        bookingCard.Controls.Add(tblBooking, 0, 1);

        // Card 2: Cấu hình Hàng đợi kép A/B (HIS-31)
        var queueCard = CreateSectionCard("Cấu hình Hàng đợi kép A/B & Chống đói lượt (HIS-31)");
        var tblQueue = CreateParamsTable();
        AddValueRow(tblQueue, 0, "Cửa sổ vào gọi sớm Nhánh A (EarlyWindowMinutes):", $"{_defaults.EarlyWindowMinutes} phút trước giờ hẹn");
        AddValueRow(tblQueue, 1, "Ngưỡng trễ giờ đẩy sang Nhánh B (LateGraceMinutes):", $"> {_defaults.LateGraceMinutes} phút sau giờ hẹn");
        AddValueRow(tblQueue, 2, "Ngưỡng chống đói lượt Controlled Aging:", $"≥ {_defaults.AgingThresholdMinutes} phút (đôn 1 B / lần)");
        AddValueRow(tblQueue, 3, "Nhịp xen kẽ Đặt trước : Trực tiếp (A : B):", $"{_defaults.InterleaveA}A : {_defaults.InterleaveB}B");
        AddValueRow(tblQueue, 4, "Nhịp Khám mới : Đọc kết quả CLS:", $"{_defaults.NewExamPerResultReview} Khám mới : 1 Đọc kết quả");
        AddValueRow(tblQueue, 5, "Số lượt chờ khi chèn lại ca Gọi nhỡ (Skip):", $"{_defaults.ReinsertAfterTurns} lượt gọi kế tiếp (vào Luồng B)");
        AddValueRow(tblQueue, 6, "Thời gian cho phép check-in sớm:", $"{_defaults.CheckInEarlyMinutes} phút");
        AddValueRow(tblQueue, 7, "Ưu tiên theo Luật KBCB 2023:", "Cấp cứu (3) → <6T / ≥75T yếu / Thai phụ nguy cơ (2) → ≥75T / NCC (1)");
        queueCard.Controls.Add(tblQueue, 0, 1);

        bookingCard.Margin = new Padding(0, 0, 8, 10);
        queueCard.Margin = new Padding(8, 0, 0, 10);

        container.Controls.Add(bookingCard, 0, 0);
        container.Controls.Add(queueCard, 1, 0);

        _lblStatus = new Label
        {
            Text = "Thông số đang đọc trực tiếp từ cấu hình hệ thống (appsettings.json → mục Booking) — chế độ chỉ xem.",
            Dock = DockStyle.Fill,
            AutoSize = true,
            UseMnemonic = false,
            ForeColor = ThemeColors.MutedText,
            Font = ClassicThemeHelper.BodyFont,
            Margin = new Padding(2, 8, 2, 12)
        };
        container.Controls.Add(_lblStatus, 0, 1);
        container.SetColumnSpan(_lblStatus, 2);

        scrollHost.Controls.Add(container);
        Controls.Add(scrollHost);
    }

    private static TableLayoutPanel CreateSectionCard(string title)
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(2),
            BackColor = ThemeColors.PanelBackground
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 2);

        var header = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0),
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(header, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.PrimaryBlue);
        header.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        });

        card.Controls.Add(header, 0, 0);
        return card;
    }

    private static TableLayoutPanel CreateParamsTable()
    {
        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(12, 10, 12, 14),
            BackColor = ThemeColors.PanelBackground
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        return tbl;
    }

    private static void AddValueRow(TableLayoutPanel table, int row, string label, string value)
    {
        table.RowCount = Math.Max(table.RowCount, row + 1);
        while (table.RowStyles.Count < table.RowCount)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        table.Controls.Add(new Label
        {
            Text = label,
            Dock = DockStyle.Fill,
            AutoSize = true,
            UseMnemonic = false,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            Margin = new Padding(0, 6, 8, 6)
        }, 0, row);

        table.Controls.Add(new Label
        {
            Text = value,
            Dock = DockStyle.Fill,
            AutoSize = true,
            UseMnemonic = false,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = ThemeColors.Text,
            Margin = new Padding(0, 6, 0, 6)
        }, 1, row);
    }
}
