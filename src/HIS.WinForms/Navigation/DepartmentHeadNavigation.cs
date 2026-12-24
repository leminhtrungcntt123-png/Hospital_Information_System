using HIS.BLL.Interfaces;
using HIS.BLL.Services;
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
        IServiceProvider? serviceProvider)
    {
        int actorId = session?.User?.AccountId ?? 0;

        T? Svc<T>(IServiceProvider? sp) where T : class
            => sp?.GetService<T>() ?? serviceProvider?.GetService<T>();

        var overviewItems = new List<AdminNavItem>
        {
            new("dept-dashboard", "Tổng quan vận hành", sp => new DepartmentHeadDashboardPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Dashboard)
        };
        if (session?.IsParaclinicalDepartment == true)
        {
            overviewItems.Insert(0, new("dept-paraclinical", "Cận lâm sàng (Trả kết quả)", sp => new ParaclinicalPage(Svc<IDoctorService>(sp), Svc<IHospitalCatalogService>(sp), session), AppIcons.Side_AuditLog));
        }

        return new AdminNavGroup[]
        {
            new("dept-overview", "Tổng quan khoa", overviewItems.ToArray(), AppIcons.Nav_Overview),
            new("dept-scheduling", "Lịch khám & Điều phối", new AdminNavItem[]
            {
                new("dept-schedules", "Lịch khám mẫu & Phân công", sp => new DepartmentSchedulePage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_WeeklyBoard),
                new("dept-shift-bidding", "Kỳ trực & Điều phối ca", sp => new DepartmentShiftBiddingPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Slots),
                new("dept-exceptions", "Duyệt nghỉ phép & Đổi ca", sp => new DepartmentExceptionPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_ApproveChange),
                new("dept-duty-shifts", "Phân công ca trực đêm", sp => new DepartmentDutyShiftPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Appointments)
            }, AppIcons.Nav_Schedule),
            new("dept-supervision", "Giám sát & Nhân sự", new AdminNavItem[]
            {
                new("dept-medical-records", "Giám sát bệnh án khoa", sp => new DepartmentMedicalRecordsPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_AuditLog),
                new("dept-inpatient-treatment", "Hồ sơ điều trị nội trú", sp => new InpatientTreatmentPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp), actorId), AppIcons.Side_AuditLog),
                new("dept-bed-map", "Sơ đồ giường bệnh", sp => new InpatientBedMapPage(Svc<IInpatientService>(sp), Svc<IDepartmentService>(sp)), AppIcons.Side_Rooms),
                new("dept-resources", "Nhân sự, Phòng & Bệnh nhân", sp => new DepartmentResourcesPage(Svc<IDepartmentHeadService>(sp), actorId), AppIcons.Side_Staff)
            }, AppIcons.Nav_OrgStaff)
        };
    }
}
