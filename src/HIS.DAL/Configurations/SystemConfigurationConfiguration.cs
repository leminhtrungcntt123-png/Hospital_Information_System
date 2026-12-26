using HIS.DAL.Converters;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class SystemConfigurationConfiguration : IEntityTypeConfiguration<SystemConfiguration>
{
    public void Configure(EntityTypeBuilder<SystemConfiguration> builder)
    {
        builder.ToTable("system_configurations");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.ConfigKey).HasMaxLength(100).IsRequired();
        builder.HasIndex(e => e.ConfigKey)
            .IsUnique()
            .HasDatabaseName("ix_system_configurations_config_key");

        builder.Property(e => e.ConfigValue).HasMaxLength(500).IsRequired();
        builder.Property(e => e.DataType)
            .HasConversion<UpperSnakeCaseEnumConverter<ConfigDataType>>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(e => e.Category)
            .HasConversion<UpperSnakeCaseEnumConverter<ConfigCategory>>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(e => e.Unit).HasMaxLength(30);
        builder.Property(e => e.Description).HasMaxLength(500).IsRequired();
        builder.Property(e => e.MinValue).HasPrecision(18, 2);
        builder.Property(e => e.MaxValue).HasPrecision(18, 2);
        builder.Property(e => e.IsEditable).HasDefaultValue(true);
        builder.Property(e => e.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(e => e.RowVersion).IsRowVersion();

        builder.HasOne(e => e.UpdatedByAccount)
            .WithMany()
            .HasForeignKey(e => e.UpdatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
