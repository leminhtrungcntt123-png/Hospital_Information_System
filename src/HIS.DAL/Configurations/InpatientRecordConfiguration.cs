using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class InpatientRecordConfiguration : IEntityTypeConfiguration<InpatientRecord>
{
    public void Configure(EntityTypeBuilder<InpatientRecord> builder)
    {
        builder.ToTable("inpatient_records");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.ExamDateTime).HasColumnType("timestamp without time zone");
        builder.Property(e => e.PrimaryDiagnosisCode).HasMaxLength(20);
        builder.Property(e => e.PrimaryDiagnosisDesc).HasMaxLength(255);
        builder.Property(e => e.RecordedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");
        builder.Property(e => e.UpdatedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");

        builder.HasOne(e => e.Admission)
            .WithMany(a => a.Records)
            .HasForeignKey(e => e.AdmissionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Doctor)
            .WithMany(d => d.InpatientRecords)
            .HasForeignKey(e => e.DoctorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.AdmissionId, e.ExamDateTime })
            .HasDatabaseName("idx_inpatient_records_admission_exam");
    }
}
