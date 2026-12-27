using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HIS.DAL;

public class UtcToUnspecifiedDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcToUnspecifiedDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc ? DateTime.SpecifyKind(v, DateTimeKind.Unspecified) : v,
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}

public class UtcToUnspecifiedNullableDateTimeConverter : ValueConverter<DateTime?, DateTime?>
{
    public UtcToUnspecifiedNullableDateTimeConverter()
        : base(
            v => v.HasValue && v.Value.Kind == DateTimeKind.Utc ? DateTime.SpecifyKind(v.Value, DateTimeKind.Unspecified) : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
    {
    }
}

public class AppDbContext : DbContext
{
    private readonly TimeProvider _timeProvider;

    public AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider timeProvider)
        : base(options)
    {
        _timeProvider = timeProvider;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcToUnspecifiedDateTimeConverter>();

        configurationBuilder.Properties<DateTime?>()
            .HaveConversion<UtcToUnspecifiedNullableDateTimeConverter>();
    }

    public virtual DbSet<Role> Roles => Set<Role>();
    public virtual DbSet<ServiceType> ServiceTypes => Set<ServiceType>();
    public virtual DbSet<AppointmentStatus> AppointmentStatuses => Set<AppointmentStatus>();
    public virtual DbSet<Account> Accounts => Set<Account>();
    public virtual DbSet<Department> Departments => Set<Department>();
    public virtual DbSet<DutyShift> DutyShifts => Set<DutyShift>();
    public virtual DbSet<ClinicRoom> ClinicRooms => Set<ClinicRoom>();
    public virtual DbSet<Patient> Patients => Set<Patient>();
    public virtual DbSet<AccountPatientProfile> AccountPatientProfiles => Set<AccountPatientProfile>();
    public virtual DbSet<Doctor> Doctors => Set<Doctor>();
    public virtual DbSet<Nurse> Nurses => Set<Nurse>();
    public virtual DbSet<DepartmentHead> DepartmentHeads => Set<DepartmentHead>();
    public virtual DbSet<Medication> Medications => Set<Medication>();
    public virtual DbSet<Service> Services => Set<Service>();
    public virtual DbSet<InsurancePlan> InsurancePlans => Set<InsurancePlan>();
    public virtual DbSet<InsuranceCard> InsuranceCards => Set<InsuranceCard>();
    public virtual DbSet<SchedulingPeriod> SchedulingPeriods => Set<SchedulingPeriod>();
    public virtual DbSet<DoctorSchedule> DoctorSchedules => Set<DoctorSchedule>();
    public virtual DbSet<ScheduleException> ScheduleExceptions => Set<ScheduleException>();
    public virtual DbSet<AppointmentSlot> AppointmentSlots => Set<AppointmentSlot>();
    public virtual DbSet<QueueCounter> QueueCounters => Set<QueueCounter>();
    public virtual DbSet<RoomQueueState> RoomQueueStates => Set<RoomQueueState>();
    public virtual DbSet<Appointment> Appointments => Set<Appointment>();
    public virtual DbSet<AppointmentStatusHistory> AppointmentStatusHistories => Set<AppointmentStatusHistory>();
    public virtual DbSet<Notification> Notifications => Set<Notification>();
    public virtual DbSet<VitalSigns> VitalSigns => Set<VitalSigns>();
    public virtual DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public virtual DbSet<SurgeryRecord> SurgeryRecords => Set<SurgeryRecord>();
    public virtual DbSet<LabOrder> LabOrders => Set<LabOrder>();
    public virtual DbSet<LabResult> LabResults => Set<LabResult>();
    public virtual DbSet<LabTestParameter> LabTestParameters => Set<LabTestParameter>();
    public virtual DbSet<LabResultItem> LabResultItems => Set<LabResultItem>();
    public virtual DbSet<Prescription> Prescriptions => Set<Prescription>();
    public virtual DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public virtual DbSet<Invoice> Invoices => Set<Invoice>();
    public virtual DbSet<Payment> Payments => Set<Payment>();
    public virtual DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public virtual DbSet<AccessLog> AccessLogs => Set<AccessLog>();
    public virtual DbSet<InpatientBed> InpatientBeds => Set<InpatientBed>();
    public virtual DbSet<InpatientAdmission> InpatientAdmissions => Set<InpatientAdmission>();
    public virtual DbSet<InpatientRecord> InpatientRecords => Set<InpatientRecord>();
    public virtual DbSet<InpatientVitalSign> InpatientVitalSigns => Set<InpatientVitalSign>();
    public virtual DbSet<SystemConfiguration> SystemConfigurations => Set<SystemConfiguration>();
    public virtual DbSet<SystemConfigurationHistory> SystemConfigurationHistories => Set<SystemConfigurationHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.UseIdentityAlwaysColumns();

        modelBuilder.HasSequence<long>("inpatient_admission_code_seq")
            .StartsAt(1)
            .IncrementsBy(1);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var utcNow = _timeProvider.GetLocalNow().DateTime;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Modified)
            {
                if (entry.Entity is Account account)
                {
                    account.UpdatedAt = utcNow;
                }
                else if (entry.Entity is Appointment appointment)
                {
                    appointment.UpdatedAt = utcNow;
                }
                else if (entry.Entity is MedicalRecord medicalRecord)
                {
                    medicalRecord.UpdatedAt = utcNow;
                }
                else if (entry.Entity is InpatientAdmission admission)
                {
                    admission.UpdatedAt = utcNow;
                }
                else if (entry.Entity is InpatientRecord inpatientRecord)
                {
                    inpatientRecord.UpdatedAt = utcNow;
                }
                else if (entry.Entity is RoomQueueState roomQueueState)
                {
                    roomQueueState.UpdatedAt = utcNow;
                }
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}

