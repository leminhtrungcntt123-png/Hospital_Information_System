using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class SurgeryRecordConfiguration : IEntityTypeConfiguration<SurgeryRecord>
{
    public void Configure(EntityTypeBuilder<SurgeryRecord> builder)
    {
        builder.ToTable("surgery_records");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.ProcedureName).HasMaxLength(255).IsRequired();
        builder.Property(e => e.SurgeryType).HasMaxLength(50);
        builder.Property(e => e.AnesthesiaMethod).HasMaxLength(100);
        builder.Property(e => e.SurgeryStartTime).HasColumnType("timestamp without time zone");
        builder.Property(e => e.SurgeryEndTime).HasColumnType("timestamp without time zone");
        builder.Property(e => e.RecoveryRoom).HasMaxLength(100);
        builder.Property(e => e.RecoveryStatus).HasMaxLength(50).HasDefaultValue("Đang hồi tỉnh");
        builder.Property(e => e.CreatedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");
        builder.Property(e => e.UpdatedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");

        builder.HasOne(e => e.MedicalRecord)
            .WithMany(m => m.SurgeryRecords)
            .HasForeignKey(e => e.MedicalRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(e => e.Surgeon)
            .WithMany()
            .HasForeignKey(e => e.SurgeonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.MedicalRecordId).HasDatabaseName("idx_surgery_records_medical_record");
    }
}
