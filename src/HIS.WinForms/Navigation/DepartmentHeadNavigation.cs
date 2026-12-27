using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages;
using HIS.WinForms.Pages.AdminClassic;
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

        AdminNavGroup BuildSchedulingGroup() => new("dept-scheduling", "Lịch khám & Điều phối", new AdminNavItem[]
        {
            new("dept-coord", "Tổng quan điều phối", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 0, true), AppIcons.Side_WeeklyBoard),
            new("dept-sched-manage", "Lịch mẫu, Duyệt ca & Sinh Slot", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 1, true), AppIcons.Side_WeeklyBoard),
            new("dept-sched-exceptions", "Duyệt nghỉ & Đổi ca", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 2, true), AppIcons.Side_WeeklyBoard),
            new("dept-sched-duty", "Phân công trực đêm", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 3, true), AppIcons.Side_WeeklyBoard),
            new("dept-sched-monitor", "Giám sát khoa", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 4, true), AppIcons.Side_WeeklyBoard),
            new("dept-sched-my", "Lịch của tôi & Xin nghỉ", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 5, true), AppIcons.Side_WeeklyBoard),
            new("dept-sched-bid", "Đăng ký ca tuần tới", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!, 6, true), AppIcons.Side_WeeklyBoard),
            new("dept-doctor-kpi", "KPI Bác sĩ trong khoa", sp => new DoctorKpiPage(Svc<IAdminReportService>(sp), Svc<IDepartmentService>(sp), Svc<IDepartmentHeadService>(sp), session), AppIcons.Report_DeptStats)
        }, AppIcons.Nav_Schedule);

        if (effectiveDeptType == DepartmentType.Paraclinical)
        {
            return new AdminNavGroup[]
            {
                new("dept-cls", "Khoa Cận lâm sàng", new AdminNavItem[]
                {
                    new("dept-paraclinical", "Tiếp nhận & Trả KQ CLS", sp => new ParaclinicalPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), session), AppIcons.Side_Dashboard),
                    new("dept-lab-params", "Cấu hình chỉ số XN", sp => new LabParameterConfigPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), actorId), AppIcons.Side_Services)
                }, AppIcons.Nav_Overview),
                BuildSchedulingGroup()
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
            BuildSchedulingGroup(),
            new("dept-supervision", "Nội trú & Nhân sự khoa", new AdminNavItem[]
            {
                new("dept-inpatient-treatment", "Hồ sơ điều trị nội trú", sp => new InpatientTreatmentPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_AuditLog),
                new("dept-bed-map", "Sơ đồ giường bệnh", sp => new InpatientBedMapPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), null, actorId), AppIcons.Side_Rooms),
                new("dept-resources", "Nhân sự, Phòng & Bệnh nhân", sp => new DepartmentResourcesPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Staff)
            }, AppIcons.Nav_OrgStaff)
        };
    }
}
