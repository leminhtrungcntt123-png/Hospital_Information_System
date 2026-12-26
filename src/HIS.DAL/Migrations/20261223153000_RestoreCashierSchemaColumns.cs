using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HIS.DAL.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223153000_RestoreCashierSchemaColumns")]
public sealed class RestoreCashierSchemaColumns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The model snapshots already include these columns, but the original Up methods do not.
        // Some existing databases received the columns from seed/compatibility scripts.
        migrationBuilder.Sql("""
            ALTER TABLE patients
                ADD COLUMN IF NOT EXISTS allergies character varying(500);

            ALTER TABLE appointments
                ADD COLUMN IF NOT EXISTS contact_email character varying(100);

            ALTER TABLE medical_records
                ADD COLUMN IF NOT EXISTS follow_up_date date;

            ALTER TABLE doctors
                ADD COLUMN IF NOT EXISTS academic_title character varying(30),
                ADD COLUMN IF NOT EXISTS avatar_url character varying(500),
                ADD COLUMN IF NOT EXISTS short_bio character varying(300),
                ADD COLUMN IF NOT EXISTS biography text,
                ADD COLUMN IF NOT EXISTS years_of_experience smallint NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS is_public boolean NOT NULL DEFAULT true,
                ADD COLUMN IF NOT EXISTS is_featured boolean NOT NULL DEFAULT false,
                ADD COLUMN IF NOT EXISTS display_order integer NOT NULL DEFAULT 100,
                ADD COLUMN IF NOT EXISTS employment_type character varying(20) NOT NULL DEFAULT 'FULL_TIME',
                ADD COLUMN IF NOT EXISTS min_shifts_per_week smallint NOT NULL DEFAULT 2,
                ADD COLUMN IF NOT EXISTS max_shifts_per_week smallint NOT NULL DEFAULT 10;

            ALTER TABLE appointment_slots
                ADD COLUMN IF NOT EXISTS schedule_id integer;

            ALTER TABLE access_logs
                ALTER COLUMN id TYPE bigint,
                ALTER COLUMN account_id DROP NOT NULL,
                ADD COLUMN IF NOT EXISTS details text,
                ADD COLUMN IF NOT EXISTS entity_id integer,
                ADD COLUMN IF NOT EXISTS entity_name character varying(50),
                ADD COLUMN IF NOT EXISTS is_success boolean NOT NULL DEFAULT true,
                ADD COLUMN IF NOT EXISTS severity character varying(20) NOT NULL DEFAULT 'INFO',
                ADD COLUMN IF NOT EXISTS user_agent character varying(255);

            CREATE INDEX IF NOT EXISTS idx_slots_schedule ON appointment_slots (schedule_id);
            CREATE INDEX IF NOT EXISTS idx_access_logs_action_time ON access_logs (action, occurred_at);
            CREATE INDEX IF NOT EXISTS idx_access_logs_entity ON access_logs (entity_name, entity_id)
                WHERE entity_name IS NOT NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Earlier snapshots already expect this schema. Keep existing columns and their data
        // when rolling back this repair, including columns that predate this migration.
    }
}
