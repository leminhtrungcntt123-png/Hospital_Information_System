using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddDoctorScheduleExpiredStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE doctor_schedules DROP CONSTRAINT IF EXISTS ck_doctor_schedules_status;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_doctor_schedules_status",
                table: "doctor_schedules",
                sql: "status IN ('BIDDING','APPROVED','REJECTED','REALLOCATED','CANCELLED','EXPIRED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE doctor_schedules DROP CONSTRAINT IF EXISTS ck_doctor_schedules_status;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_doctor_schedules_status",
                table: "doctor_schedules",
                sql: "status IN ('BIDDING','APPROVED','REJECTED','REALLOCATED','CANCELLED')");
        }
    }
}
