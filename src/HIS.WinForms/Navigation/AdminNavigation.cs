using System.Windows.Forms;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.BLL.Services;
using HIS.WinForms.Pages;
using HIS.WinForms.Pages.AdminClassic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HIS.WinForms.Navigation;

public sealed record AdminNavItem(string Key, string Title, Func<IServiceProvider?, UserControl> CreatePage, Image? Icon = null, Image? RibbonIcon = null);

public sealed record AdminNavGroup(string Key, string Title, IReadOnlyList<AdminNavItem> Items, Image? Icon = null);

/// <summary>
/// Cấu hình cây điều hướng Admin theo mô hình Top Nav -> Sidebar -> Content.
/// Tách biệt khỏi MainForm và các Page để dễ bảo trì và mở rộng.
/// </summary>
public static class AdminNavigation
{
    public static IReadOnlyList<AdminNavGroup> BuildGroups(
        UserSession? session,
        IServiceProvider? serviceProvider)
    {
        int actorId = session?.User?.AccountId ?? 0;
        var bookingOptions = serviceProvider?.GetService<IOptions<BookingOptions>>()?.Value ?? new BookingOptions();

        T? Svc<T>(IServiceProvider? sp) where T : class
            => sp?.GetService<T>() ?? serviceProvider?.GetService<T>();

        return new AdminNavGroup[]
        {
            new("overview", "Tổng quan", new AdminNavItem[]
            {
                new("dashboard", "Bảng điều khiển", sp => new AdminDashboardPage(Svc<IAdminReportService>(sp), actorId, sp ?? serviceProvider), AppIcons.Side_Dashboard, AppIcons.Rib_Dashboard)
            }, AppIcons.Nav_Overview),
            new("org", "Tổ chức & Nhân sự", new AdminNavItem[]
            {
                new("staff", "Nhân sự & Tài khoản", sp =>
                {
                    var svc = Svc<IStaffService>(sp);
                    return svc != null ? new StaffPage(svc, Svc<IDepartmentService>(sp), actorId) : new PlaceholderPage("Nhân sự & Tài khoản", "Dịch vụ IStaffService chưa được đăng ký.");
                }, AppIcons.Side_Staff),
                new("account-lock", "Khóa / Mở khóa tài khoản", sp => new AccountSecurityPage(Svc<IStaffService>(sp), Svc<IStaffService>(sp), actorId), AppIcons.Side_LockAccount),
                new("departments", "Khoa chuyên môn", sp =>
                {
                    var svc = Svc<IDepartmentService>(sp);
                    return svc != null ? new DepartmentPage(svc) : new PlaceholderPage("Khoa chuyên môn", "Dịch vụ IDepartmentService chưa được đăng ký.");
                }, AppIcons.Side_Department),
                new("rooms", "Quản lý Phòng khám", sp => new RoomManagementPage(Svc<IHospitalCatalogService>(sp), Svc<IDepartmentService>(sp)), AppIcons.Side_Rooms),
                new("inpatient-beds", "Giường bệnh & Định mức tạm ứng", sp => new AdminInpatientBedPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp)), AppIcons.Side_Rooms)
            }, AppIcons.Nav_OrgStaff),
            new("catalog", "Danh mục & Tài chính", new AdminNavItem[]
            {
                new("services", "Danh mục Dịch vụ", sp => new ServiceCatalogPage(Svc<IHospitalCatalogService>(sp)), AppIcons.Side_Services),
                new("lab-parameters", "Chỉ số Xét nghiệm CLS", sp => new LabParameterConfigPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), actorId), AppIcons.Side_Services),
                new("medications", "Danh mục Thuốc", sp => new MedicationCatalogPage(Svc<IHospitalCatalogService>(sp)), AppIcons.Side_Medications),
                new("billing", "Hóa đơn & Thu chi", sp => new BillingOverviewPage(Svc<IBillingService>(sp)), AppIcons.Side_Billing)
            }, AppIcons.Side_Billing),
            new("scheduling", "Lịch khám & Vận hành", new AdminNavItem[]
            {
                new("weekly-board", "Bảng lịch trực tuần", sp => new WeeklyScheduleBoardPage(Svc<IDepartmentService>(sp), Svc<IDepartmentHeadService>(sp)), AppIcons.Side_WeeklyBoard),
                new("admin-sched-manage", "Lịch mẫu, Duyệt ca & Sinh Slot", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 1, true), AppIcons.Side_WeeklyBoard),
                new("admin-sched-exceptions", "Duyệt nghỉ & Đổi ca", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 2, true), AppIcons.Side_ApproveChange),
                new("admin-sched-duty", "Phân công trực đêm", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 3, true), AppIcons.Side_WeeklyBoard),
                new("schedule-requests", "Duyệt yêu cầu đổi lịch", sp => new ScheduleChangeApprovalPage(Svc<IScheduleChangeService>(sp), actorId), AppIcons.Side_ApproveChange)
            }, AppIcons.Nav_Schedule),
            new("reports-system", "Báo cáo & Hệ thống", new AdminNavItem[]
            {
                new("revenue", "Báo cáo doanh thu", sp => new RevenueReportPage(Svc<IAdminReportService>(sp), actorId), AppIcons.Report_Revenue),
                new("dept-stats", "Thống kê lượt khám khoa", sp => new DepartmentStatsPage(Svc<IAdminReportService>(sp), actorId), AppIcons.Report_DeptStats),
                new("doctor-kpi", "KPI Bác sĩ theo Khoa", sp => new DoctorKpiPage(Svc<IAdminReportService>(sp), Svc<IDepartmentService>(sp), Svc<IDepartmentHeadService>(sp), session), AppIcons.Report_DeptStats),
                new("audit-logs", "Nhật ký hoạt động", sp => new AuditLogPage(Svc<IAdminReportService>(sp), actorId), AppIcons.Side_AuditLog),
                new("booking-config", "Cấu hình hệ thống", sp => new BookingConfigPage(Svc<ISystemConfigurationService>(sp), actorId, bookingOptions), AppIcons.Side_Settings)
            }, AppIcons.Nav_Reports)
        };
    }
}
