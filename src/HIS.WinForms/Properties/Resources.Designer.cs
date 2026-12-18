#nullable enable
using System.Drawing;
using System.Globalization;
using System.Resources;

namespace HIS.WinForms.Properties;

public static class Resources
{
    private static ResourceManager? _resourceMan;

    public static ResourceManager ResourceManager =>
        _resourceMan ??= new ResourceManager("HIS.WinForms.Properties.Resources", typeof(Resources).Assembly);

    public static CultureInfo? Culture { get; set; }

    public static Bitmap Nav_OrgStaff => (Bitmap)ResourceManager.GetObject("Nav_OrgStaff", Culture)!;
    public static Bitmap Nav_Overview => (Bitmap)ResourceManager.GetObject("Nav_Overview", Culture)!;
    public static Bitmap Nav_Reports => (Bitmap)ResourceManager.GetObject("Nav_Reports", Culture)!;
    public static Bitmap Nav_Schedule => (Bitmap)ResourceManager.GetObject("Nav_Schedule", Culture)!;
    public static Bitmap Nav_Security => (Bitmap)ResourceManager.GetObject("Nav_Security", Culture)!;
    public static Bitmap Nav_Logout => (Bitmap)ResourceManager.GetObject("Nav_Logout", Culture)!;
    public static Bitmap Side_Appointments => (Bitmap)ResourceManager.GetObject("Side_Appointments", Culture)!;
    public static Bitmap Side_ApproveChange => (Bitmap)ResourceManager.GetObject("Side_ApproveChange", Culture)!;
    public static Bitmap Side_AuditLog => (Bitmap)ResourceManager.GetObject("Side_AuditLog", Culture)!;
    public static Bitmap Side_Dashboard => (Bitmap)ResourceManager.GetObject("Side_Dashboard", Culture)!;
    public static Bitmap Side_Department => (Bitmap)ResourceManager.GetObject("Side_Department", Culture)!;
    public static Bitmap Side_LockAccount => (Bitmap)ResourceManager.GetObject("Side_LockAccount", Culture)!;
    public static Bitmap Side_Lookup => (Bitmap)ResourceManager.GetObject("Side_Lookup", Culture)!;
    public static Bitmap Side_Settings => (Bitmap)ResourceManager.GetObject("Side_Settings", Culture)!;
    public static Bitmap Side_Slots => (Bitmap)ResourceManager.GetObject("Side_Slots", Culture)!;
    public static Bitmap Side_Staff => (Bitmap)ResourceManager.GetObject("Side_Staff", Culture)!;
    public static Bitmap Side_WeeklyBoard => (Bitmap)ResourceManager.GetObject("Side_WeeklyBoard", Culture)!;
    public static Bitmap Kpi_Appointments => (Bitmap)ResourceManager.GetObject("Kpi_Appointments", Culture)!;
    public static Bitmap Kpi_Doctors => (Bitmap)ResourceManager.GetObject("Kpi_Doctors", Culture)!;
    public static Bitmap Kpi_Patients => (Bitmap)ResourceManager.GetObject("Kpi_Patients", Culture)!;
    public static Bitmap Kpi_Revenue => (Bitmap)ResourceManager.GetObject("Kpi_Revenue", Culture)!;
    public static Bitmap Act_Add => (Bitmap)ResourceManager.GetObject("Act_Add", Culture)!;
    public static Bitmap Act_Approve => (Bitmap)ResourceManager.GetObject("Act_Approve", Culture)!;
    public static Bitmap Act_Close => (Bitmap)ResourceManager.GetObject("Act_Close", Culture)!;
    public static Bitmap Act_Delete => (Bitmap)ResourceManager.GetObject("Act_Delete", Culture)!;
    public static Bitmap Act_Edit => (Bitmap)ResourceManager.GetObject("Act_Edit", Culture)!;
    public static Bitmap Act_Export => (Bitmap)ResourceManager.GetObject("Act_Export", Culture)!;
    public static Bitmap Act_Filter => (Bitmap)ResourceManager.GetObject("Act_Filter", Culture)!;
    public static Bitmap Act_Lock => (Bitmap)ResourceManager.GetObject("Act_Lock", Culture)!;
    public static Bitmap Act_Refresh => (Bitmap)ResourceManager.GetObject("Act_Refresh", Culture)!;
    public static Bitmap Act_Reject => (Bitmap)ResourceManager.GetObject("Act_Reject", Culture)!;
    public static Bitmap Act_Save => (Bitmap)ResourceManager.GetObject("Act_Save", Culture)!;
    public static Bitmap Act_Search => (Bitmap)ResourceManager.GetObject("Act_Search", Culture)!;
    public static Bitmap Act_View => (Bitmap)ResourceManager.GetObject("Act_View", Culture)!;
    public static Bitmap Status_Clock => (Bitmap)ResourceManager.GetObject("Status_Clock", Culture)!;
    public static Bitmap Status_Danger => (Bitmap)ResourceManager.GetObject("Status_Danger", Culture)!;
    public static Bitmap Status_DbErr => (Bitmap)ResourceManager.GetObject("Status_DbErr", Culture)!;
    public static Bitmap Status_DbOk => (Bitmap)ResourceManager.GetObject("Status_DbOk", Culture)!;
    public static Bitmap Status_Success => (Bitmap)ResourceManager.GetObject("Status_Success", Culture)!;
    public static Bitmap Status_User => (Bitmap)ResourceManager.GetObject("Status_User", Culture)!;
    public static Bitmap Status_Warning => (Bitmap)ResourceManager.GetObject("Status_Warning", Culture)!;
    public static Bitmap Report_DeptStats => (Bitmap)ResourceManager.GetObject("Report_DeptStats", Culture)!;
    public static Bitmap Report_Revenue => (Bitmap)ResourceManager.GetObject("Report_Revenue", Culture)!;
    public static Bitmap Rib_Dashboard => (Bitmap)ResourceManager.GetObject("Rib_Dashboard", Culture)!;
    public static Bitmap Rib_Appointments => (Bitmap)ResourceManager.GetObject("Rib_Appointments", Culture)!;
    public static Bitmap Rib_Lookup => (Bitmap)ResourceManager.GetObject("Rib_Lookup", Culture)!;
}
