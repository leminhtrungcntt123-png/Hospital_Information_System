using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HIS.DAL.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261228000000_RestoreSchedulingSchema")]
public sealed class RestoreSchedulingSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Earlier snapshots describe the scheduling model, but their Up methods did not create it.
        // Some installations already have these objects, so retain their definitions and data.
        migrationBuilder.Sql("""
            ALTER TABLE clinic_rooms ADD COLUMN IF NOT EXISTS is_active boolean NOT NULL DEFAULT true;

            CREATE TABLE IF NOT EXISTS scheduling_periods (
                id integer GENERATED ALWAYS AS IDENTITY CONSTRAINT pk_scheduling_periods PRIMARY KEY,
                department_id integer CONSTRAINT fk_scheduling_periods_departments_department_id
                    REFERENCES departments(id) ON DELETE RESTRICT,
                name varchar(100) NOT NULL,
                start_date date NOT NULL,
                end_date date NOT NULL,
                bidding_opens_at timestamp NOT NULL,
                bidding_closes_at timestamp NOT NULL,
                status varchar(20) NOT NULL DEFAULT 'OPEN',
                created_by integer CONSTRAINT fk_scheduling_periods_accounts_created_by
                    REFERENCES accounts(id) ON DELETE RESTRICT,
                created_at timestamp NOT NULL DEFAULT now(),
                CONSTRAINT ck_period_dates CHECK (end_date >= start_date AND bidding_closes_at > bidding_opens_at),
                CONSTRAINT ck_scheduling_periods_status CHECK (status IN ('DRAFT','OPEN','REVIEWING','PUBLISHED','CLOSED'))
            );

            ALTER TABLE doctor_schedules
                ADD COLUMN IF NOT EXISTS period_id integer CONSTRAINT fk_doctor_schedules_scheduling_periods_period_id
                    REFERENCES scheduling_periods(id) ON DELETE RESTRICT,
                ADD COLUMN IF NOT EXISTS department_id integer CONSTRAINT fk_doctor_schedules_departments_department_id
                    REFERENCES departments(id) ON DELETE RESTRICT,
                ADD COLUMN IF NOT EXISTS work_date date,
                ADD COLUMN IF NOT EXISTS is_hot_shift boolean NOT NULL DEFAULT false,
                ADD COLUMN IF NOT EXISTS status varchar(20) NOT NULL DEFAULT 'BIDDING'
                    CONSTRAINT ck_doctor_schedules_status
                    CHECK (status IN ('BIDDING','APPROVED','REJECTED','REALLOCATED','CANCELLED')),
                ADD COLUMN IF NOT EXISTS doctor_note varchar(255),
                ADD COLUMN IF NOT EXISTS reallocated_from_id integer CONSTRAINT fk_doctor_schedules_doctor_schedules_reallocated_from_id
                    REFERENCES doctor_schedules(id) ON DELETE RESTRICT,
                ADD COLUMN IF NOT EXISTS reviewed_by integer CONSTRAINT fk_doctor_schedules_accounts_reviewed_by
                    REFERENCES accounts(id) ON DELETE RESTRICT,
                ADD COLUMN IF NOT EXISTS reviewed_at timestamp,
                ADD COLUMN IF NOT EXISTS created_at timestamp NOT NULL DEFAULT now(),
                ALTER COLUMN room_id DROP NOT NULL,
                ALTER COLUMN start_time SET DEFAULT '07:30:00',
                ALTER COLUMN end_time SET DEFAULT '11:30:00',
                ALTER COLUMN slot_duration_minutes SET DEFAULT 30;

            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM pg_attribute
                    WHERE attrelid = 'doctor_schedules'::regclass AND attname = 'effective_from' AND NOT attisdropped
                ) THEN
                    -- Keep the original ID for the first dated occurrence. Existing slots on later
                    -- dates receive their own occurrence so each appointment keeps its original day.
                    CREATE TEMP TABLE legacy_schedule_dates ON COMMIT DROP AS
                    SELECT s.id AS legacy_id,
                           COALESCE(a.slot_date, s.effective_from
                               + ((s.day_of_week - EXTRACT(DOW FROM s.effective_from)::integer + 7) % 7)) AS work_date,
                           d.department_id,
                           ROW_NUMBER() OVER (
                               PARTITION BY s.id ORDER BY a.slot_date NULLS LAST
                           ) AS occurrence,
                           NULL::integer AS new_id
                    FROM doctor_schedules s
                    JOIN doctors d ON d.id = s.doctor_id
                    LEFT JOIN (
                        SELECT DISTINCT schedule_id, start_time::date AS slot_date
                        FROM appointment_slots
                        WHERE schedule_id IS NOT NULL
                    ) a ON a.schedule_id = s.id
                    WHERE s.work_date IS NULL;

                    UPDATE doctor_schedules s
                    SET work_date = ld.work_date,
                        department_id = ld.department_id,
                        status = CASE WHEN s.is_active THEN 'APPROVED' ELSE 'CANCELLED' END
                    FROM legacy_schedule_dates ld
                    WHERE s.id = ld.legacy_id AND ld.occurrence = 1;

                    -- The columns remain available for auditing old recurring schedule rules.
                    ALTER TABLE doctor_schedules
                        ALTER COLUMN day_of_week DROP NOT NULL,
                        ALTER COLUMN effective_from DROP NOT NULL;

                    UPDATE legacy_schedule_dates
                    SET new_id = nextval(pg_get_serial_sequence('doctor_schedules', 'id'))
                    WHERE occurrence > 1;

                    INSERT INTO doctor_schedules (
                        id, doctor_id, department_id, room_id, work_date, shift, start_time, end_time,
                        slot_duration_minutes, status
                    ) OVERRIDING SYSTEM VALUE
                    SELECT ld.new_id, s.doctor_id, ld.department_id, s.room_id, ld.work_date, s.shift,
                           s.start_time, s.end_time, s.slot_duration_minutes, s.status
                    FROM legacy_schedule_dates ld
                    JOIN doctor_schedules s ON s.id = ld.legacy_id
                    WHERE ld.new_id IS NOT NULL;

                    UPDATE appointment_slots slot
                    SET schedule_id = ld.new_id
                    FROM legacy_schedule_dates ld
                    WHERE ld.new_id IS NOT NULL AND slot.schedule_id = ld.legacy_id
                      AND slot.start_time::date = ld.work_date;

                END IF;

                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conrelid = 'doctor_schedules'::regclass
                        AND conname = 'ck_schedule_time'
                ) THEN
                    ALTER TABLE doctor_schedules ADD CONSTRAINT ck_schedule_time CHECK (end_time > start_time);
                END IF;

                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conrelid = 'doctor_schedules'::regclass
                        AND conname = 'ck_approved_requires_room'
                ) THEN
                    ALTER TABLE doctor_schedules ADD CONSTRAINT ck_approved_requires_room
                        CHECK (status <> 'APPROVED' OR room_id IS NOT NULL);
                END IF;
            END $$;

            ALTER TABLE doctor_schedules
                ALTER COLUMN department_id SET NOT NULL,
                ALTER COLUMN work_date SET NOT NULL;

            ALTER TABLE duty_shifts
                ADD COLUMN IF NOT EXISTS period_id integer CONSTRAINT fk_duty_shifts_scheduling_periods_period_id
                    REFERENCES scheduling_periods(id) ON DELETE RESTRICT,
                ADD COLUMN IF NOT EXISTS status varchar(20) NOT NULL DEFAULT 'APPROVED'
                    CONSTRAINT ck_duty_shifts_status CHECK (status IN ('BIDDING','APPROVED','REJECTED','CANCELLED'));

            ALTER TABLE schedule_exceptions
                ADD COLUMN IF NOT EXISTS schedule_id integer CONSTRAINT fk_schedule_exceptions_doctor_schedules_schedule_id
                    REFERENCES doctor_schedules(id) ON DELETE RESTRICT;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint WHERE conrelid = 'appointment_slots'::regclass
                        AND contype = 'f' AND confrelid = 'doctor_schedules'::regclass
                ) THEN
                    ALTER TABLE appointment_slots ADD CONSTRAINT fk_appointment_slots_doctor_schedules_schedule_id
                        FOREIGN KEY (schedule_id) REFERENCES doctor_schedules(id) ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE INDEX IF NOT EXISTS ix_scheduling_periods_department_id ON scheduling_periods (department_id);
            CREATE INDEX IF NOT EXISTS ix_scheduling_periods_created_by ON scheduling_periods (created_by);
            CREATE INDEX IF NOT EXISTS ix_doctor_schedules_period_id ON doctor_schedules (period_id);
            CREATE INDEX IF NOT EXISTS ix_doctor_schedules_reallocated_from_id ON doctor_schedules (reallocated_from_id);
            CREATE INDEX IF NOT EXISTS ix_doctor_schedules_reviewed_by ON doctor_schedules (reviewed_by);
            CREATE INDEX IF NOT EXISTS ix_duty_shifts_period_id ON duty_shifts (period_id);
            CREATE INDEX IF NOT EXISTS ix_schedule_exceptions_schedule_id ON schedule_exceptions (schedule_id);
            CREATE INDEX IF NOT EXISTS idx_schedules_demand_grid ON doctor_schedules (department_id, work_date, shift, status);
            CREATE INDEX IF NOT EXISTS idx_schedules_doctor_rotation ON doctor_schedules (doctor_id, work_date, is_hot_shift, status);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_doctor_active_shift ON doctor_schedules (doctor_id, work_date, shift)
                WHERE status IN ('BIDDING', 'APPROVED');
            CREATE UNIQUE INDEX IF NOT EXISTS uq_room_collision_guard ON doctor_schedules (room_id, work_date, shift)
                WHERE status = 'APPROVED';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The preceding EF model already expects these objects. Keep repaired schema and data.
    }
}
