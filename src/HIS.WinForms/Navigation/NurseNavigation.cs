using HIS.BLL.Interfaces;
using HIS.BLL.Security;
using HIS.BLL.Services;
using HIS.WinForms.Pages;
using HIS.WinForms.Pages.NurseClassic;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Navigation;

/// <summary>
/// Cây điều hướng Classic cho vai trò Điều dưỡng / Lễ tân (NURSE) và Thu ngân (ketoan),
/// dùng chung khung Top Nav -> Sidebar -> Content với Admin, Trưởng khoa và Bác sĩ.
/// </summary>
public static class NurseNavigation
{
    /// <summary>
    /// Xây dựng danh sách nhóm điều hướng Classic cho điều dưỡng hoặc thu ngân.
    /// </summary>
    public static IReadOnlyList<AdminNavGroup> BuildGroups(
        UserSession? session,
        IServiceProvider? serviceProvider)
    {
        int actorId = session?.User?.AccountId ?? 0;
        bool isCashierOnly = session?.IsCashierAccount == true;

        T? Svc<T>(IServiceProvider? sp) where T : class
            => sp?.GetService<T>() ?? serviceProvider?.GetService<T>();

        if (isCashierOnly)
        {
            return new AdminNavGroup[]
            {
                new("nurse-cashier-grp", "Thu ngân & Tiếp đón", new AdminNavItem[]
                {
                    new("nurse-cashier", "Thu ngân Ngoại trú & BHYT", sp => new NurseCashierPage(Svc<IBillingService>(sp), Svc<ICashierShiftService>(sp), actorId), AppIcons.Side_Billing),
                    new("nurse-inpatient-cashier", "Thu ngân Nội trú (Tạm ứng & Ra viện)", sp => new InpatientCashierPage(Svc<IInpatientService>(sp), Svc<ICashierShiftService>(sp), actorId), AppIcons.Side_Billing),
                    new("nurse-reception", "Tiếp đón & Gọi số", sp => new NurseReceptionPage(Svc<IReceptionService>(sp), actorId, Svc<IServiceScopeFactory>(sp)), AppIcons.Side_Appointments)
                }, AppIcons.Nav_Overview),
                new("nurse-records", "Hồ sơ người khám", new AdminNavItem[]
                {
                    new("nurse-patients", "Người khám trong khoa", sp => new NursePatientsPage(Svc<INurseDashboardService>(sp), Svc<IBillingService>(sp), actorId), AppIcons.Side_Staff)
                }, AppIcons.Nav_OrgStaff)
            };
        }

        return new AdminNavGroup[]
        {
            new("nurse-work", "Công việc hôm nay", new AdminNavItem[]
            {
                new("nurse-dashboard", "Bàn làm việc", sp => new NurseDashboardPage(Svc<INurseDashboardService>(sp), actorId), AppIcons.Side_Dashboard),
                new("nurse-reception", "Tiếp đón & Gọi số", sp => new NurseReceptionPage(Svc<IReceptionService>(sp), actorId, Svc<IServiceScopeFactory>(sp)), AppIcons.Side_Appointments),
                new("nurse-vitals", "Đo sinh hiệu ngoại trú", sp => new NurseVitalSignsPage(Svc<IVitalSignsService>(sp), actorId), AppIcons.Kpi_Patients),
                new("nurse-cashier", "Thu ngân Ngoại trú & BHYT", sp => new NurseCashierPage(Svc<IBillingService>(sp), Svc<ICashierShiftService>(sp), actorId), AppIcons.Side_Billing),
                new("nurse-inpatient-cashier", "Thu ngân Nội trú", sp => new InpatientCashierPage(Svc<IInpatientService>(sp), Svc<ICashierShiftService>(sp), actorId), AppIcons.Side_Billing)
            }, AppIcons.Nav_Overview),
            new("nurse-inpatient-grp", "Điều trị Nội trú", new AdminNavItem[]
            {
                new("nurse-inpatient-admit", "Tiếp nhận & Xếp giường", sp => new InpatientAdmissionPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_Appointments),
                new("nurse-inpatient-treatment", "Hồ sơ điều trị & Sinh hiệu NT", sp => new InpatientTreatmentPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_AuditLog),
                new("nurse-bed-map", "Sơ đồ giường bệnh", sp => new InpatientBedMapPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp)), AppIcons.Side_Rooms)
            }, AppIcons.Nav_Schedule),
            new("nurse-records", "Hồ sơ người khám", new AdminNavItem[]
            {
                new("nurse-patients", "Người khám trong khoa", sp => new NursePatientsPage(Svc<INurseDashboardService>(sp), Svc<IBillingService>(sp), actorId), AppIcons.Side_Staff)
            }, AppIcons.Nav_OrgStaff)
        };
    }
}
