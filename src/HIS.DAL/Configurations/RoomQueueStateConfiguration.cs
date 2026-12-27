using HIS.DAL.Converters;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HIS.DAL.Configurations;

public class RoomQueueStateConfiguration : IEntityTypeConfiguration<RoomQueueState>
{
    public void Configure(EntityTypeBuilder<RoomQueueState> builder)
    {
        builder.ToTable("room_queue_states", t =>
        {
            t.HasCheckConstraint("ck_room_queue_states_shift", "shift IN ('MORNING','AFTERNOON')");
            t.HasCheckConstraint("ck_room_queue_states_consecutive_a", "consecutive_normal_a_calls >= 0");
            t.HasCheckConstraint("ck_room_queue_states_consecutive_b", "consecutive_normal_b_calls >= 0");
            t.HasCheckConstraint("ck_room_queue_states_consecutive_new_exam", "consecutive_new_exam_calls >= 0");
            t.HasCheckConstraint("ck_room_queue_states_total_calls", "total_calls_count >= 0");
            t.HasCheckConstraint("ck_room_queue_states_recall_count", "recall_count >= 0");
        });

        builder.HasKey(e => new { e.QueueDate, e.RoomId, e.Shift });

        builder.Property(e => e.Shift)
            .HasConversion<UpperSnakeCaseEnumConverter<ExamShift>>()
            .HasMaxLength(10);

        builder.Property(e => e.ConsecutiveNormalACalls).HasDefaultValue(0);
        builder.Property(e => e.ConsecutiveNormalBCalls).HasDefaultValue(0);
        builder.Property(e => e.LastCallWasAgedB).HasDefaultValue(false);
        builder.Property(e => e.ConsecutiveNewExamCalls).HasDefaultValue(0);
        builder.Property(e => e.TotalCallsCount).HasDefaultValue(0);
        builder.Property(e => e.CurrentAppointmentId);
        builder.Property(e => e.LastCalledAt).HasColumnType("timestamp without time zone");
        builder.Property(e => e.RecallCount).HasDefaultValue(0);
        builder.Property(e => e.UpdatedAt).HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");

        builder.HasOne(e => e.Room)
            .WithMany(r => r.RoomQueueStates)
            .HasForeignKey(e => e.RoomId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.CurrentAppointment)
            .WithMany()
            .HasForeignKey(e => e.CurrentAppointmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
