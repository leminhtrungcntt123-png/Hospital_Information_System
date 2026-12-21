using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class InpatientAdmissionConfiguration : IEntityTypeConfiguration<InpatientAdmission>
{
    public void Configure(EntityTypeBuilder<InpatientAdmission> builder)
    {
        builder.ToTable("inpatient_admissions");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.AdmissionCode).HasMaxLength(30).IsRequired();
        builder.Property(e => e.AdmissionDate).HasColumnType("timestamp without time zone");
        builder.Property(e => e.DischargeDate).HasColumnType("timestamp without time zone");
        builder.Property(e => e.AdmissionReason).HasMaxLength(500).IsRequired();
        builder.Property(e => e.InitialDiagnosis).HasMaxLength(500).IsRequired();
        builder.Property(e => e.DischargeDiagnosis).HasMaxLength(500);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.CreatedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");
        builder.Property(e => e.UpdatedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");

        builder.HasOne(e => e.Patient)
            .WithMany(p => p.InpatientAdmissions)
            .HasForeignKey(e => e.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Department)
            .WithMany(d => d.InpatientAdmissions)
            .HasForeignKey(e => e.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Bed)
            .WithMany(b => b.Admissions)
            .HasForeignKey(e => e.BedId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AttendingDoctor)
            .WithMany(d => d.InpatientAdmissions)
            .HasForeignKey(e => e.AttendingDoctorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceAppointment)
            .WithMany()
            .HasForeignKey(e => e.SourceAppointmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.AdmissionCode)
            .IsUnique()
            .HasDatabaseName("uq_inpatient_admissions_code");

        builder.HasIndex(e => new { e.DepartmentId, e.Status })
            .HasDatabaseName("idx_inpatient_admissions_dept_status");
    }
}
