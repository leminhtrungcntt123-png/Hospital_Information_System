using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class LabTestParameterConfiguration : IEntityTypeConfiguration<LabTestParameter>
{
    public void Configure(EntityTypeBuilder<LabTestParameter> builder)
    {
        builder.ToTable("lab_test_parameters");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Name).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Unit).HasMaxLength(50);
        builder.Property(e => e.ReferenceRange).HasMaxLength(100);
        builder.Property(e => e.DisplayOrder).HasDefaultValue(0);
        builder.Property(e => e.IsActive).HasDefaultValue(true);

        builder.HasOne(e => e.Service)
            .WithMany(s => s.LabTestParameters)
            .HasForeignKey(e => e.ServiceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
