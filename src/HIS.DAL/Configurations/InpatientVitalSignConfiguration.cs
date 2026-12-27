using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class InpatientVitalSignConfiguration : IEntityTypeConfiguration<InpatientVitalSign>
{
    public void Configure(EntityTypeBuilder<InpatientVitalSign> builder)
    {
        builder.ToTable("inpatient_vital_signs");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Temperature).HasPrecision(4, 1);
        builder.Property(e => e.Weight).HasPrecision(5, 2);
        builder.Property(e => e.Notes).HasMaxLength(500);
        builder.Property(e => e.RecordedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");

        builder.HasOne(e => e.Admission)
            .WithMany(a => a.VitalSigns)
            .HasForeignKey(e => e.AdmissionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.RecordedByNurse)
            .WithMany(n => n.RecordedInpatientVitalSigns)
            .HasForeignKey(e => e.RecordedByNurseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.AdmissionId, e.RecordedAt })
            .HasDatabaseName("idx_inpatient_vitals_admission_time");
    }
}
