using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddDualQueueAndPatientBookingFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_appointments_room_id;");

            migrationBuilder.AddColumn<DateTime>(
                name: "health_data_consent_at",
                table: "patients",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "no_show_count",
                table: "patients",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "consent_accepted_at",
                table: "appointments",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_late_arrival",
                table: "appointments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_reinserted",
                table: "appointments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "priority_reason",
                table: "appointments",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "queue_sequence",
                table: "appointments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "queue_stage",
                table: "appointments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "WAITING_NEW_EXAM");

            migrationBuilder.AddColumn<DateTime>(
                name: "ready_at",
                table: "appointments",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "reinsert_at_call_seq",
                table: "appointments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "reschedule_count",
                table: "appointments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "skip_count",
                table: "appointments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "skipped_at",
                table: "appointments",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "room_queue_states",
                columns: table => new
                {
                    queue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    room_id = table.Column<int>(type: "integer", nullable: false),
                    shift = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    consecutive_normal_a_calls = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    consecutive_normal_b_calls = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_call_was_aged_b = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    consecutive_new_exam_calls = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    total_calls_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    current_appointment_id = table.Column<int>(type: "integer", nullable: true),
                    last_called_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    recall_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room_queue_states", x => new { x.queue_date, x.room_id, x.shift });
                    table.CheckConstraint("ck_room_queue_states_consecutive_a", "consecutive_normal_a_calls >= 0");
                    table.CheckConstraint("ck_room_queue_states_consecutive_b", "consecutive_normal_b_calls >= 0");
                    table.CheckConstraint("ck_room_queue_states_consecutive_new_exam", "consecutive_new_exam_calls >= 0");
                    table.CheckConstraint("ck_room_queue_states_recall_count", "recall_count >= 0");
                    table.CheckConstraint("ck_room_queue_states_shift", "shift IN ('MORNING','AFTERNOON')");
                    table.CheckConstraint("ck_room_queue_states_total_calls", "total_calls_count >= 0");
                    table.ForeignKey(
                        name: "fk_room_queue_states_appointments_current_appointment_id",
                        column: x => x.current_appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_room_queue_states_clinic_rooms_room_id",
                        column: x => x.room_id,
                        principalTable: "clinic_rooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_patients_no_show_count",
                table: "patients",
                sql: "no_show_count >= 0");

            migrationBuilder.CreateIndex(
                name: "idx_appointments_room_queue",
                table: "appointments",
                columns: new[] { "room_id", "status_id", "queue_stage", "priority_level" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_queue_stage",
                table: "appointments",
                sql: "queue_stage IN ('WAITING_NEW_EXAM','IN_CONSULTATION','SKIPPED','WAITING_FOR_LABS','READY_FOR_RESULT_REVIEW')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_reschedule_count",
                table: "appointments",
                sql: "reschedule_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_skip_count",
                table: "appointments",
                sql: "skip_count >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_room_queue_states_current_appointment_id",
                table: "room_queue_states",
                column: "current_appointment_id");

            migrationBuilder.CreateIndex(
                name: "ix_room_queue_states_room_id",
                table: "room_queue_states",
                column: "room_id");

            migrationBuilder.Sql("""
                UPDATE appointments
                SET queue_sequence = CAST(SUBSTRING(queue_number FROM '[0-9]+') AS integer),
                    queue_number = CASE
                        WHEN queue_number ~ '^O[0-9]+$' THEN 'A' || LPAD(SUBSTRING(queue_number FROM '[0-9]+'), 3, '0')
                        WHEN queue_number ~ '^W[0-9]+$' THEN 'B' || LPAD(SUBSTRING(queue_number FROM '[0-9]+'), 3, '0')
                        WHEN queue_number ~ '^[AB][0-9]+$' THEN LEFT(queue_number, 1) || LPAD(SUBSTRING(queue_number FROM '[0-9]+'), 3, '0')
                        ELSE queue_number
                    END
                WHERE queue_number IS NOT NULL AND queue_number ~ '^[OWAB][0-9]+$';

                UPDATE appointments a
                SET ready_at = COALESCE(
                    (SELECT v.recorded_at FROM vital_signs v WHERE v.appointment_id = a.id LIMIT 1),
                    a.checked_in_at,
                    a.created_at
                )
                WHERE (a.status_id IN (4, 5) OR (a.status_id = 3 AND a.priority_level >= 3)) AND a.ready_at IS NULL;

                UPDATE patients p
                SET no_show_count = sub.cnt
                FROM (
                    SELECT patient_id, COUNT(*)::integer AS cnt
                    FROM appointments
                    WHERE status_id = 8
                    GROUP BY patient_id
                ) sub
                WHERE p.id = sub.patient_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "room_queue_states");

            migrationBuilder.DropCheckConstraint(
                name: "ck_patients_no_show_count",
                table: "patients");

            migrationBuilder.DropIndex(
                name: "idx_appointments_room_queue",
                table: "appointments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_queue_stage",
                table: "appointments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_reschedule_count",
                table: "appointments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_skip_count",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "health_data_consent_at",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "no_show_count",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "consent_accepted_at",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "is_late_arrival",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "is_reinserted",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "priority_reason",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "queue_sequence",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "queue_stage",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "ready_at",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "reinsert_at_call_seq",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "reschedule_count",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "skip_count",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "skipped_at",
                table: "appointments");

            migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS ix_appointments_room_id ON appointments (room_id);");
        }
    }
}
