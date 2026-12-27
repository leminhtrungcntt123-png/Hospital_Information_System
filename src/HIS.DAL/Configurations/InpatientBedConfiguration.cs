using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class InpatientBedConfiguration : IEntityTypeConfiguration<InpatientBed>
{
    public void Configure(EntityTypeBuilder<InpatientBed> builder)
    {
        builder.ToTable("inpatient_beds", t =>
            t.HasCheckConstraint("ck_inpatient_beds_daily_rate_non_negative", "daily_rate >= 0"));
        builder.HasKey(e => e.Id);

        builder.Property(e => e.RoomNumber).HasMaxLength(30).IsRequired();
        builder.Property(e => e.BedCode).HasMaxLength(30).IsRequired();
        builder.Property(e => e.DailyRate).HasPrecision(12, 2);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);

        builder.HasOne(e => e.Department)
            .WithMany(d => d.InpatientBeds)
            .HasForeignKey(e => e.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.DepartmentId, e.BedCode })
            .IsUnique()
            .HasDatabaseName("uq_inpatient_beds_dept_code");
    }
}
