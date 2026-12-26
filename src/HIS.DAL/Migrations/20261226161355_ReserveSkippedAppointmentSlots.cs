using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class ReserveSkippedAppointmentSlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_patient_slot_active",
                table: "appointments");

            migrationBuilder.CreateIndex(
                name: "uq_patient_slot_active",
                table: "appointments",
                columns: new[] { "patient_id", "slot_id" },
                unique: true,
                filter: "slot_id IS NOT NULL AND status_id IN (1,2,3,4,5,11)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_patient_slot_active",
                table: "appointments");

            migrationBuilder.CreateIndex(
                name: "uq_patient_slot_active",
                table: "appointments",
                columns: new[] { "patient_id", "slot_id" },
                unique: true,
                filter: "slot_id IS NOT NULL AND status_id IN (1,2,3,4,5)");
        }
    }
}
