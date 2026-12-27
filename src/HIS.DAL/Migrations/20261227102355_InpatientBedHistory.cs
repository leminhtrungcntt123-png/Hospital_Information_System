using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class InpatientBedHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inpatient_bed_history",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    admission_id = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<int>(type: "integer", nullable: false),
                    bed_id = table.Column<int>(type: "integer", nullable: false),
                    bed_label = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    daily_rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    billable_days = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    transfer_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inpatient_bed_history", x => x.id);
                    table.CheckConstraint("ck_bed_history_period", "ended_at IS NULL OR ended_at >= started_at");
                    table.ForeignKey(
                        name: "fk_inpatient_bed_history_departments_department_id",
                        column: x => x.department_id,
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_bed_history_inpatient_admissions_admission_id",
                        column: x => x.admission_id,
                        principalTable: "inpatient_admissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inpatient_bed_history_inpatient_beds_bed_id",
                        column: x => x.bed_id,
                        principalTable: "inpatient_beds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_bed_history_admission_id",
                table: "inpatient_bed_history",
                column: "admission_id",
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_bed_history_admission_id_started_at",
                table: "inpatient_bed_history",
                columns: new[] { "admission_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_bed_history_bed_id",
                table: "inpatient_bed_history",
                column: "bed_id");

            migrationBuilder.CreateIndex(
                name: "ix_inpatient_bed_history_department_id",
                table: "inpatient_bed_history",
                column: "department_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inpatient_bed_history");
        }
    }
}
