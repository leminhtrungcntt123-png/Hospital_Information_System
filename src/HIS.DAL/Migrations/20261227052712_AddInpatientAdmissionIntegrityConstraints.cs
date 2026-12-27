using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddInpatientAdmissionIntegrityConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "inpatient_admission_code_seq");

            migrationBuilder.Sql("""
                SELECT setval(
                    'public.inpatient_admission_code_seq',
                    GREATEST(
                        COALESCE((SELECT MAX(id) FROM inpatient_admissions), 0),
                        COALESCE((SELECT COUNT(*) FROM inpatient_admissions), 0),
                        COALESCE((SELECT MAX(CAST(substring(admission_code FROM '(\d+)$') AS bigint)) FROM inpatient_admissions WHERE admission_code ~ '^NT-\d{8}-\d+$'), 0)
                    ) + 1,
                    false
                );
                """);

            migrationBuilder.CreateIndex(
                name: "uq_inpatient_admissions_active_bed",
                table: "inpatient_admissions",
                column: "bed_id",
                unique: true,
                filter: "status = 'Admitted'");

            migrationBuilder.CreateIndex(
                name: "uq_inpatient_admissions_active_patient",
                table: "inpatient_admissions",
                column: "patient_id",
                unique: true,
                filter: "status = 'Admitted'");

            migrationBuilder.CreateIndex(
                name: "uq_inpatient_admissions_source_appointment",
                table: "inpatient_admissions",
                column: "source_appointment_id",
                unique: true,
                filter: "source_appointment_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_inpatient_admissions_active_bed",
                table: "inpatient_admissions");

            migrationBuilder.DropIndex(
                name: "uq_inpatient_admissions_active_patient",
                table: "inpatient_admissions");

            migrationBuilder.DropIndex(
                name: "uq_inpatient_admissions_source_appointment",
                table: "inpatient_admissions");

            migrationBuilder.DropSequence(
                name: "inpatient_admission_code_seq");
        }
    }
}
