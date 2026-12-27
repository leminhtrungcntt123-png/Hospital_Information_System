using HIS.BLL.Interfaces;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages;
using HIS.WinForms.Pages.DoctorClassic;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.WinForms.Navigation;

/// <summary>
/// Cây điều hướng Classic cho vai trò Bác sĩ (DOCTOR),
/// dùng chung khung Top Nav -> Sidebar -> Content với Admin và Trưởng khoa.
/// </summary>
public static class DoctorNavigation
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
                new("doc-cls", "Khoa Cận lâm sàng", new AdminNavItem[]
                {
                    new("doc-paraclinical", "Tiếp nhận & Trả KQ CLS", sp => new ParaclinicalPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), session), AppIcons.Side_Dashboard)
                }, AppIcons.Nav_Overview),
                new("doc-scheduling", "Lịch trực & Đăng ký ca", new AdminNavItem[]
                {
                    new("doc-my-schedule", "Lịch trực & Đăng ký ca", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!), AppIcons.Side_WeeklyBoard)
                }, AppIcons.Nav_Schedule)
            };
        }

        return new AdminNavGroup[]
        {
            new("doc-clinical", "Khám bệnh & Nội trú", new AdminNavItem[]
            {
                new("doc-consult", "Khám ngoại trú & Chỉ định CLS", sp => new ConsultationPage(Svc<IDoctorService>(sp)!, Svc<IQueueService>(sp)!, Svc<IVitalSignsService>(sp)!, Svc<IHospitalCatalogService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<IDepartmentHeadService>(sp)!, session!), AppIcons.Side_Dashboard),
                new("doc-completed-records", "Hồ sơ đã hoàn tất", sp => new CompletedRecordsPage(Svc<IDoctorService>(sp)!, Svc<IDepartmentHeadService>(sp)!, session!), AppIcons.Side_AuditLog),
                new("doc-queue", "Cấp cứu & Phẫu thuật (Classic)", sp => new DoctorConsultationPage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), Svc<IHospitalCatalogService>(sp), actorId, Svc<IDepartmentService>(sp), Svc<IQueueService>(sp), Svc<IInpatientService>(sp), Svc<IServiceScopeFactory>(sp)), AppIcons.Side_Appointments),
                new("doc-inpatient", "Hồ sơ điều trị nội trú", sp => new InpatientTreatmentPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_AuditLog),
                new("doc-bed-map", "Sơ đồ giường bệnh", sp => new InpatientBedMapPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), null, actorId), AppIcons.Side_Rooms)
            }, AppIcons.Nav_Overview),
            new("doc-patients", "Bệnh nhân", new AdminNavItem[]
            {
                new("doc-patient-list", "Tra cứu bệnh nhân", sp => new DoctorPatientsPage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), actorId, Svc<IDepartmentService>(sp)), AppIcons.Side_Staff)
            }, AppIcons.Nav_OrgStaff),
            new("doc-scheduling", "Lịch trực & Đăng ký ca", new AdminNavItem[]
            {
                new("doc-my-schedule", "Lịch của tôi & Đăng ký ca", sp => new SchedulingPage(Svc<IDepartmentHeadService>(sp)!, Svc<IDoctorService>(sp)!, Svc<IDepartmentService>(sp)!, Svc<ISlotGenerationService>(sp)!, Svc<IScheduleChangeService>(sp)!, session!), AppIcons.Side_WeeklyBoard)
            }, AppIcons.Nav_Schedule)
        };
    }
}
