using FluentValidation;
using HIS.BLL.Common;
using HIS.BLL.Interfaces;
using HIS.BLL.Options;
using HIS.BLL.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HIS.BLL;

public static class BusinessServiceCollectionExtensions
{
    public static IServiceCollection AddHisBusiness(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<TimeProvider, VietnamTimeProvider>();
        services.AddSingleton<QueueDispatchPolicy>();
        services.AddMemoryCache();

        services.AddOptions<BookingOptions>()
            .Bind(configuration.GetSection(BookingOptions.SectionName))
            .Validate(options =>
            {
                var context = new System.ComponentModel.DataAnnotations.ValidationContext(options);
                var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
                return System.ComponentModel.DataAnnotations.Validator.TryValidateObject(options, context, validationResults, true);
            }, "BookingOptions validation failed")
            .ValidateOnStart();

        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName));

        services.AddOptions<BillingOptions>()
            .Bind(configuration.GetSection(BillingOptions.SectionName));

        services.AddValidatorsFromAssembly(typeof(BusinessServiceCollectionExtensions).Assembly);

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IPatientProfileService, PatientProfileService>();
        services.AddScoped<IPatientPortalService, PatientPortalService>();
        services.AddScoped<IPatientAccessService, PatientAccessService>();
        services.AddScoped<IGuestBookingService, GuestBookingService>();
        services.AddScoped<ISlotGenerationService, SlotGenerationService>();
        services.AddScoped<IScheduleChangeService, ScheduleChangeService>();
        services.AddScoped<IQueueService, QueueService>();
        services.AddScoped<IReceptionService, ReceptionService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<CashierQrService>();
        services.AddScoped<ICashierShiftService, CashierShiftService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IDoctorService, DoctorService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<IAdminReportService, AdminReportService>();
        services.AddScoped<IDepartmentHeadService, DepartmentHeadService>();
        services.AddScoped<IVitalSignsService, VitalSignsService>();
        services.AddScoped<INurseDashboardService, NurseDashboardService>();
        services.AddScoped<IHospitalCatalogService, HospitalCatalogService>();
        services.AddScoped<IInpatientService, InpatientService>();
        services.AddScoped<ISystemConfigurationService, SystemConfigurationService>();
        services.AddScoped<IOverdueMaintenanceService, OverdueMaintenanceService>();

        return services;
    }
}
