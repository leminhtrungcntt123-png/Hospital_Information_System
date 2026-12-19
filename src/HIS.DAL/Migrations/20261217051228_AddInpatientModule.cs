using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddInpatientModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inpatient_beds",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    department_id = table.Column<int>(type: "integer", nullable: false),
                    room_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bed_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    daily_rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inpatient_beds", x => x.id);
                    table.ForeignKey(
                        name: "fk_inpatient_beds_departments_department_id",
                        column: x => x.department_id,
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inpatient_admissions",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    admission_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    patient_id = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<int>(type: "integer", nullable: false),
                    bed_id = table.Column<int>(type: "integer", nullable: false),
                    attending_doctor_id = table.Column<int>(type: "integer", nullable: false),
                    source_appointment_id = table.Column<int>(type: "integer", nullable: true),
                    admission_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    discharge_date = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    admission_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    initial_diagnosis = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    discharge_diagnosis = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    discharge_summary = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inpatient_admissions", x => x.id);
                    table.ForeignKey(
                        name: "fk_inpatient_admissions_appointments_source_appointment_id",
                        column: x => x.source_appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_admissions_departments_department_id",
                        column: x => x.department_id,
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_admissions_doctors_attending_doctor_id",
                        column: x => x.attending_doctor_id,
                        principalTable: "doctors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_admissions_inpatient_beds_bed_id",
                        column: x => x.bed_id,
                        principalTable: "inpatient_beds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_admissions_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inpatient_records",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    admission_id = table.Column<int>(type: "integer", nullable: false),
                    doctor_id = table.Column<int>(type: "integer", nullable: false),
                    exam_date_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    symptoms = table.Column<string>(type: "text", nullable: true),
                    clinical_examination = table.Column<string>(type: "text", nullable: true),
                    primary_diagnosis_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    primary_diagnosis_desc = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    progress_notes = table.Column<string>(type: "text", nullable: true),
                    treatment_plan = table.Column<string>(type: "text", nullable: true),
                    recorded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inpatient_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_inpatient_records_doctors_doctor_id",
                        column: x => x.doctor_id,
                        principalTable: "doctors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_records_inpatient_admissions_admission_id",
                        column: x => x.admission_id,
                        principalTable: "inpatient_admissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inpatient_vital_signs",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    admission_id = table.Column<int>(type: "integer", nullable: false),
                    recorded_by_nurse_id = table.Column<int>(type: "integer", nullable: false),
                    pulse = table.Column<int>(type: "integer", nullable: true),
                    systolic_bp = table.Column<int>(type: "integer", nullable: true),
                    diastolic_bp = table.Column<int>(type: "integer", nullable: true),
                    temperature = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    respiratory_rate = table.Column<int>(type: "integer", nullable: true),
                    spo2 = table.Column<int>(type: "integer", nullable: true),
                    weight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    recorded_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inpatient_vital_signs", x => x.id);
                    table.ForeignKey(
                        name: "fk_inpatient_vital_signs_inpatient_admissions_admission_id",
                        column: x => x.admission_id,
                        principalTable: "inpatient_admissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_vital_signs_nurses_recorded_by_nurse_id",
                        column: x => x.recorded_by_nurse_id,
                        principalTable: "nurses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "idx_inpatient_admissions_dept_status",
                table: "inpatient_admissions",
                columns: new[] { "department_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_admissions_attending_doctor_id",
                table: "inpatient_admissions",
                column: "attending_doctor_id");

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_admissions_bed_id",
                table: "inpatient_admissions",
                column: "bed_id");

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_admissions_patient_id",
                table: "inpatient_admissions",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_admissions_source_appointment_id",
                table: "inpatient_admissions",
                column: "source_appointment_id");

            migrationBuilder.CreateIndex(
                name: "uq_inpatient_admissions_code",
                table: "inpatient_admissions",
                column: "admission_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_inpatient_beds_dept_code",
                table: "inpatient_beds",
                columns: new[] { "department_id", "bed_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_inpatient_records_admission_exam",
                table: "inpatient_records",
                columns: new[] { "admission_id", "exam_date_time" });

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_records_doctor_id",
                table: "inpatient_records",
                column: "doctor_id");

            migrationBuilder.CreateIndex(
                name: "idx_inpatient_vitals_admission_time",
                table: "inpatient_vital_signs",
                columns: new[] { "admission_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_vital_signs_recorded_by_nurse_id",
                table: "inpatient_vital_signs",
                column: "recorded_by_nurse_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inpatient_records");

            migrationBuilder.DropTable(
                name: "inpatient_vital_signs");

            migrationBuilder.DropTable(
                name: "inpatient_admissions");

            migrationBuilder.DropTable(
                name: "inpatient_beds");
        }
    }
}
