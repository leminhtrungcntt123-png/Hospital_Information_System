using HIS.BLL.Interfaces;
using HIS.BLL.Services;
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
        IServiceProvider? serviceProvider)
    {
        int actorId = session?.User?.AccountId ?? 0;

        T? Svc<T>(IServiceProvider? sp) where T : class
            => sp?.GetService<T>() ?? serviceProvider?.GetService<T>();

        var clinicalItems = new List<AdminNavItem>();
        if (session?.IsParaclinicalDepartment == true)
        {
            clinicalItems.Add(new("doc-paraclinical", "Cận lâm sàng (Trả kết quả)", sp => new ParaclinicalPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), session), AppIcons.Side_AuditLog));
        }

        clinicalItems.AddRange(new AdminNavItem[]
        {
            new("doc-queue", "Hàng đợi & Khám bệnh", sp => new DoctorConsultationPage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), Svc<IHospitalCatalogService>(sp), actorId, Svc<IDepartmentService>(sp), Svc<IQueueService>(sp), Svc<IInpatientService>(sp), Svc<IServiceScopeFactory>(sp)), AppIcons.Side_Dashboard),
            new("doc-records", "Bệnh án & Cận lâm sàng", sp => new DoctorMedicalRecordsPage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), Svc<IHospitalCatalogService>(sp), actorId, Svc<IDepartmentService>(sp)), AppIcons.Side_AuditLog),
            new("doc-inpatient", "Hồ sơ điều trị nội trú", sp => new InpatientTreatmentPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_AuditLog),
            new("doc-bed-map", "Sơ đồ giường bệnh", sp => new InpatientBedMapPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp)), AppIcons.Side_Rooms)
        });

        return new AdminNavGroup[]
        {
            new("doc-clinical", "Khám bệnh & Hàng đợi", clinicalItems.ToArray(), AppIcons.Nav_Overview),
            new("doc-patients", "Bệnh nhân", new AdminNavItem[]
            {
                new("doc-patient-list", "Tra cứu bệnh nhân", sp => new DoctorPatientsPage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), actorId, Svc<IDepartmentService>(sp)), AppIcons.Side_Staff)
            }, AppIcons.Nav_OrgStaff),
            new("doc-scheduling", "Lịch trực & Đấu thầu ca", new AdminNavItem[]
            {
                new("doc-my-schedule", "Lịch khám & Ca trực", sp => new DoctorSchedulePage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), Svc<IScheduleChangeService>(sp), actorId, Svc<IDepartmentService>(sp)), AppIcons.Side_WeeklyBoard),
                new("doc-shift-bidding", "Đăng ký / Đấu thầu ca", sp => new DoctorShiftBiddingPage(Svc<IDoctorService>(sp), Svc<IDepartmentHeadService>(sp), actorId, Svc<IDepartmentService>(sp)), AppIcons.Side_Slots)
            }, AppIcons.Nav_Schedule)
        };
    }
}
