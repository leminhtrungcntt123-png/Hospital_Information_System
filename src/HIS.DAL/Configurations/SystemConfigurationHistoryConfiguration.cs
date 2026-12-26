using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class SystemConfigurationHistoryConfiguration : IEntityTypeConfiguration<SystemConfigurationHistory>
{
    public void Configure(EntityTypeBuilder<SystemConfigurationHistory> builder)
    {
        builder.ToTable("system_configuration_histories");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.OldValue).HasMaxLength(500).IsRequired();
        builder.Property(e => e.NewValue).HasMaxLength(500).IsRequired();
        builder.Property(e => e.ChangedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(e => e.Reason).HasMaxLength(500).IsRequired();

        builder.HasIndex(e => new { e.ConfigurationId, e.ChangedAt })
            .HasDatabaseName("ix_sys_config_histories_config_changed_at");

        builder.HasOne(e => e.Configuration)
            .WithMany(c => c.Histories)
            .HasForeignKey(e => e.ConfigurationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ChangedByAccount)
            .WithMany()
            .HasForeignKey(e => e.ChangedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
