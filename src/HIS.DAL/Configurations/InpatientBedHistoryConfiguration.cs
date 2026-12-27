using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public sealed class InpatientBedHistoryConfiguration : IEntityTypeConfiguration<InpatientBedHistory>
{
    public void Configure(EntityTypeBuilder<InpatientBedHistory> b)
    {
        b.ToTable("inpatient_bed_history", t => t.HasCheckConstraint("ck_bed_history_period",
            "ended_at IS NULL OR ended_at >= started_at"));
        b.HasOne<InpatientAdmission>().WithMany(a => a.BedHistory).HasForeignKey(x => x.AdmissionId);
        b.HasOne<InpatientBed>().WithMany().HasForeignKey(x => x.BedId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.StartedAt).HasColumnType("timestamp without time zone");
        b.Property(x => x.EndedAt).HasColumnType("timestamp without time zone");
        b.Property(x => x.DailyRate).HasPrecision(12, 2);
        b.Property(x => x.Amount).HasPrecision(12, 2);
        b.Property(x => x.BillableDays).HasPrecision(18, 10);
        b.HasIndex(x => x.AdmissionId).IsUnique().HasFilter("ended_at IS NULL");
        b.HasIndex(x => new { x.AdmissionId, x.StartedAt });
    }
}
