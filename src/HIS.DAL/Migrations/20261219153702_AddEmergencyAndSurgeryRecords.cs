using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddEmergencyAndSurgeryRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "emergency_intervention",
                table: "medical_records",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "emergency_outcome",
                table: "medical_records",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "emergency_triage_level",
                table: "medical_records",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_emergency",
                table: "medical_records",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "surgery_records",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    medical_record_id = table.Column<int>(type: "integer", nullable: false),
                    surgeon_id = table.Column<int>(type: "integer", nullable: false),
                    procedure_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    surgery_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    anesthesia_method = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    surgery_start_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    surgery_end_time = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    operative_findings = table.Column<string>(type: "text", nullable: true),
                    complications = table.Column<string>(type: "text", nullable: true),
                    recovery_room = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    recovery_status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValue: "Đang hồi tỉnh"),
                    recovery_notes = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_surgery_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_surgery_records_doctors_surgeon_id",
                        column: x => x.surgeon_id,
                        principalTable: "doctors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_surgery_records_medical_records_medical_record_id",
                        column: x => x.medical_record_id,
                        principalTable: "medical_records",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "idx_surgery_records_medical_record",
                table: "surgery_records",
                column: "medical_record_id");

            migrationBuilder.CreateIndex(
                name: "ix_surgery_records_surgeon_id",
                table: "surgery_records",
                column: "surgeon_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "surgery_records");

            migrationBuilder.DropColumn(
                name: "emergency_intervention",
                table: "medical_records");

            migrationBuilder.DropColumn(
                name: "emergency_outcome",
                table: "medical_records");

            migrationBuilder.DropColumn(
                name: "emergency_triage_level",
                table: "medical_records");

            migrationBuilder.DropColumn(
                name: "is_emergency",
                table: "medical_records");
        }
    }
}
