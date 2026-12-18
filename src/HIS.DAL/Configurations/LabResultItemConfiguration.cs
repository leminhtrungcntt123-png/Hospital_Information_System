using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class LabResultItemConfiguration : IEntityTypeConfiguration<LabResultItem>
{
    public void Configure(EntityTypeBuilder<LabResultItem> builder)
    {
        builder.ToTable("lab_result_items");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.ParameterName).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Unit).HasMaxLength(50);
        builder.Property(e => e.ReferenceRange).HasMaxLength(100);
        builder.Property(e => e.Value).HasMaxLength(255).IsRequired();
        builder.Property(e => e.IsAbnormal).HasDefaultValue(false);

        builder.HasOne(e => e.LabResult)
            .WithMany(r => r.Items)
            .HasForeignKey(e => e.LabResultId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(e => e.Parameter)
            .WithMany()
            .HasForeignKey(e => e.ParameterId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
