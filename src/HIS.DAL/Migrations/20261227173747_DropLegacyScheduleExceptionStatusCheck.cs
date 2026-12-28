using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class DropLegacyScheduleExceptionStatusCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Drop legacy auto-named PostgreSQL CHECK constraint left behind on DBs initialized from SQL scripts,
            // which only allowed ('PENDING','APPROVED','REJECTED') and blocked OverdueMaintenanceService from setting 'EXPIRED'.
            // The authoritative EF constraint ck_schedule_exceptions_status already permits 'EXPIRED'.
            migrationBuilder.Sql("ALTER TABLE schedule_exceptions DROP CONSTRAINT IF EXISTS schedule_exceptions_status_check;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally no-op: do not restore the obsolete legacy constraint name.
        }
    }
}
