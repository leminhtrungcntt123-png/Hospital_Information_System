using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;

namespace HIS.WinForms;

/// <summary>
/// Nạp và cache bộ icon FatCow Farm-Fresh đa sắc dạng đặc theo phong cách Microsoft Classic.
/// </summary>
public static class AppIcons
{
    private static readonly Assembly _asm = typeof(AppIcons).Assembly;
    private static readonly ConcurrentDictionary<string, Image> _cache = new();

    private static Image LoadPng(string fileName, int size)
    {
        return _cache.GetOrAdd($"{fileName}:{size}", _ =>
        {
            string resName = $"HIS.WinForms.Resources.Icons.FatCow.{fileName}";
            using var stream = _asm.GetManifestResourceStream(resName);
            if (stream == null)
            {
                return new Bitmap(size, size);
            }

            using var raw = Image.FromStream(stream);
            if (raw.Width == size && raw.Height == size)
            {
                return new Bitmap(raw);
            }

            var bmp = new Bitmap(size, size);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(raw, 0, 0, size, size);
            return bmp;
        });
    }

    private static Image LoadKpiBadge(string key, string fileName, Color bg, Color ring)
    {
        return _cache.GetOrAdd($"kpi:{key}:{fileName}", _ =>
        {
            const int s = 42;
            var bmp = new Bitmap(s, s);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            using (var b = new SolidBrush(bg))
            using (var p = new Pen(ring, 1.8f))
            {
                g.FillEllipse(b, 2f, 2f, s - 4f, s - 4f);
                g.DrawEllipse(p, 2f, 2f, s - 4f, s - 4f);
            }

            var icon = LoadPng(fileName, 26);
            g.DrawImage(icon, (s - 26) / 2, (s - 26) / 2, 26, 26);
            return bmp;
        });
    }

    // TopNav (20px)
    public static Image? Top_Home => LoadPng("house.png", 20);
    public static Image? Top_QuickReception => LoadPng("accept_button.png", 20);
    public static Image? Top_Security => LoadPng("key.png", 20);
    public static Image? Top_Logout => LoadPng("door_out.png", 20);

    // Top Nav & Nhóm điều hướng (20px)
    public static Image? Nav_OrgStaff => LoadPng("group.png", 20);
    public static Image? Nav_Overview => LoadPng("dashboard.png", 20);
    public static Image? Nav_Reports => LoadPng("chart_bar.png", 20);
    public static Image? Nav_Schedule => LoadPng("calendar.png", 20);
    public static Image? Nav_Security => LoadPng("lock.png", 20);
    public static Image? Nav_Logout => LoadPng("door_out.png", 20);

    // Sidebar (20px đa sắc cổ điển)
    public static Image? Side_Appointments => LoadPng("calendar.png", 20);
    public static Image? Side_ApproveChange => LoadPng("accept_button.png", 20);
    public static Image? Side_AuditLog => LoadPng("clock_history_frame.png", 20);
    public static Image? Side_Billing => LoadPng("money.png", 20);
    public static Image? Side_Dashboard => LoadPng("dashboard.png", 20);
    public static Image? Side_Department => LoadPng("building.png", 20);
    public static Image? Side_LockAccount => LoadPng("lock.png", 20);
    public static Image? Side_Lookup => LoadPng("find.png", 20);
    public static Image? Side_Medications => LoadPng("pill.png", 20);
    public static Image? Side_Rooms => LoadPng("hospital.png", 20);
    public static Image? Side_Services => LoadPng("stethoscope.png", 20);
    public static Image? Side_Settings => LoadPng("cog.png", 20);
    public static Image? Side_Slots => LoadPng("clock.png", 20);
    public static Image? Side_Staff => LoadPng("group.png", 20);
    public static Image? Side_WeeklyBoard => LoadPng("date.png", 20);

    // KPI Cards (badge tròn 42px với icon FatCow 26px)
    public static Image? Kpi_Patients => LoadKpiBadge("patients", "group.png",
        Color.FromArgb(224, 239, 254), Color.FromArgb(132, 182, 232));
    public static Image? Kpi_Doctors => LoadKpiBadge("doctors", "user_medical.png",
        Color.FromArgb(222, 246, 234), Color.FromArgb(124, 202, 160));
    public static Image? Kpi_Appointments => LoadKpiBadge("appointments", "calendar.png",
        Color.FromArgb(238, 230, 252), Color.FromArgb(174, 148, 220));
    public static Image? Kpi_Revenue => LoadKpiBadge("revenue", "wallet.png",
        Color.FromArgb(255, 240, 214), Color.FromArgb(232, 174, 92));

    // Action Buttons (22px)
    public static Image? Act_Add => LoadPng("add.png", 22);
    public static Image? Act_Approve => LoadPng("accept_button.png", 22);
    public static Image? Act_Close => LoadPng("cancel.png", 22);
    public static Image? Act_Delete => LoadPng("delete.png", 22);
    public static Image? Act_Edit => LoadPng("pencil.png", 22);
    public static Image? Act_Export => LoadPng("export_excel.png", 22);
    public static Image? Act_Filter => LoadPng("filter.png", 22);
    public static Image? Act_Lock => LoadPng("lock.png", 22);
    public static Image? Act_Refresh => LoadPng("arrow_refresh.png", 22);
    public static Image? Act_Reject => LoadPng("cross.png", 22);
    public static Image? Act_Save => LoadPng("diskette.png", 22);
    public static Image? Act_Search => LoadPng("magnifier.png", 22);
    public static Image? Act_View => LoadPng("eye.png", 22);

    // StatusBar (16px)
    public static Image? Status_Clock => LoadPng("clock.png", 16);
    public static Image? Status_Danger => LoadPng("cross.png", 16);
    public static Image? Status_DbErr => LoadPng("cross.png", 16);
    public static Image? Status_DbOk => LoadPng("tick.png", 16);
    public static Image? Status_Success => LoadPng("tick.png", 16);
    public static Image? Status_User => LoadPng("user.png", 16);
    public static Image? Status_Warning => LoadPng("error.png", 16);

    // Reports & Ribbon (18px)
    public static Image? Report_DeptStats => LoadPng("piechart.png", 18);
    public static Image? Report_Revenue => LoadPng("chart_bar.png", 18);
    public static Image? Rib_Dashboard => LoadPng("dashboard.png", 18);
    public static Image? Rib_Appointments => LoadPng("calendar.png", 18);
    public static Image? Rib_Lookup => LoadPng("find.png", 18);
}
