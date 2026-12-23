using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages;
using HIS.WinForms.Pages.DepartmentHeadClassic;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Navigation;

/// <summary>
/// Cây điều hướng Classic cho vai trò Trưởng khoa (DEPARTMENT_HEAD),
/// dùng chung khung Top Nav -> Sidebar -> Content với Admin Classic.
/// </summary>
public static class DepartmentHeadNavigation
{
    public static IReadOnlyList<AdminNavGroup> BuildGroups(
        UserSession? session,
        IServiceProvider? serviceProvider,
        DepartmentType? departmentType = null)
    {
        int actorId = session?.User?.AccountId ?? 0;
        var effectiveDeptType = departmentType ?? session?.DepartmentType ?? DepartmentType.Clinical;

        T? Svc<T>(IServiceProvider? sp) where T : class
            => sp?.GetService<T>() ?? serviceProvider?.GetService<T>();

        if (effectiveDeptType == DepartmentType.Paraclinical)
        {
            return new AdminNavGroup[]
            {
                new("dept-cls", "Khoa Cận lâm sàng", new AdminNavItem[]
                {
                    new("dept-paraclinical", "Tiếp nhận & Trả KQ CLS", sp => new ParaclinicalPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), session), AppIcons.Side_Dashboard),
                    new("dept-lab-params", "Cấu hình chỉ số XN", sp => new LabParameterConfigPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), actorId), AppIcons.Side_Services)
                }, AppIcons.Nav_Overview),
                new("dept-scheduling", "Điều phối & Giám sát khoa", new AdminNavItem[]
                {
                    new("dept-coord", "Điều phối Lịch, Duyệt ca & Giám sát", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!), AppIcons.Side_WeeklyBoard)
                }, AppIcons.Nav_Schedule)
            };
        }

        return new AdminNavGroup[]
        {
            new("dept-overview", "Tổng quan & Khám bệnh", new AdminNavItem[]
            {
                new("dept-dashboard", "Tổng quan vận hành", sp => new DepartmentHeadDashboardPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Dashboard),
                new("dept-consult", "Khám ngoại trú & Chỉ định CLS", sp => new ConsultationPage(Svc<IDoctorService>(sp)!, Svc<IQueueService>(sp)!, Svc<IVitalSignsService>(sp)!, Svc<IHospitalCatalogService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<IDepartmentHeadService>(sp)!, session!), AppIcons.Side_Appointments),
                new("dept-completed-records", "Hồ sơ đã hoàn tất", sp => new CompletedRecordsPage(Svc<IDoctorService>(sp)!, Svc<IDepartmentHeadService>(sp)!, session!), AppIcons.Side_AuditLog)
            }, AppIcons.Nav_Overview),
            new("dept-scheduling", "Lịch khám & Điều phối", new AdminNavItem[]
            {
                new("dept-coord", "Điều phối Lịch, Duyệt ca & Giám sát", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!), AppIcons.Side_WeeklyBoard)
            }, AppIcons.Nav_Schedule),
            new("dept-supervision", "Nội trú & Nhân sự khoa", new AdminNavItem[]
            {
                new("dept-inpatient-treatment", "Hồ sơ điều trị nội trú", sp => new InpatientTreatmentPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_AuditLog),
                new("dept-bed-map", "Sơ đồ giường bệnh", sp => new InpatientBedMapPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp)), AppIcons.Side_Rooms),
                new("dept-resources", "Nhân sự, Phòng & Bệnh nhân", sp => new DepartmentResourcesPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Staff)
            }, AppIcons.Nav_OrgStaff)
        };
    }
}
