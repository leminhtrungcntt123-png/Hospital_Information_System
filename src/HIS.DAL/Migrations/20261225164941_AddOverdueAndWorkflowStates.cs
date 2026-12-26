using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddOverdueAndWorkflowStates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE schedule_exceptions DROP CONSTRAINT IF EXISTS ck_schedule_exceptions_status;");
            migrationBuilder.Sql("ALTER TABLE lab_orders DROP CONSTRAINT IF EXISTS ck_lab_orders_status;");

            migrationBuilder.AddColumn<bool>(
                name: "is_incident",
                table: "schedule_exceptions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_urgent",
                table: "schedule_exceptions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "accepted_at",
                table: "lab_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "accepted_by",
                table: "lab_orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "not_performed_at",
                table: "lab_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "not_performed_by",
                table: "lab_orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "not_performed_reason",
                table: "lab_orders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "lab_order_id",
                table: "invoice_items",
                type: "integer",
                nullable: true);

            migrationBuilder.Sql("""
                INSERT INTO appointment_statuses (id, code, name, sort_order, is_terminal)
                VALUES (11, 'SKIPPED', 'Bỏ qua lượt', 11, false)
                ON CONFLICT (id) DO NOTHING;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_exceptions_status",
                table: "schedule_exceptions",
                sql: "status IN ('PENDING','APPROVED','REJECTED','EXPIRED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_exceptions_urgent_incident",
                table: "schedule_exceptions",
                sql: "NOT (is_urgent AND is_incident)");

            migrationBuilder.CreateIndex(
                name: "ix_lab_orders_accepted_by",
                table: "lab_orders",
                column: "accepted_by");

            migrationBuilder.CreateIndex(
                name: "ix_lab_orders_not_performed_by",
                table: "lab_orders",
                column: "not_performed_by");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lab_orders_status",
                table: "lab_orders",
                sql: "status IN ('PENDING','IN_PROGRESS','COMPLETED','NOT_PERFORMED')");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_items_lab_order_id_unique",
                table: "invoice_items",
                column: "lab_order_id",
                unique: true,
                filter: "lab_order_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_invoice_items_lab_orders_lab_order_id",
                table: "invoice_items",
                column: "lab_order_id",
                principalTable: "lab_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lab_orders_accounts_accepted_by",
                table: "lab_orders",
                column: "accepted_by",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lab_orders_accounts_not_performed_by",
                table: "lab_orders",
                column: "not_performed_by",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_invoice_items_lab_orders_lab_order_id",
                table: "invoice_items");

            migrationBuilder.DropForeignKey(
                name: "fk_lab_orders_accounts_accepted_by",
                table: "lab_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_lab_orders_accounts_not_performed_by",
                table: "lab_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_schedule_exceptions_status",
                table: "schedule_exceptions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_schedule_exceptions_urgent_incident",
                table: "schedule_exceptions");

            migrationBuilder.DropIndex(
                name: "ix_lab_orders_accepted_by",
                table: "lab_orders");

            migrationBuilder.DropIndex(
                name: "ix_lab_orders_not_performed_by",
                table: "lab_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lab_orders_status",
                table: "lab_orders");

            migrationBuilder.DropIndex(
                name: "ix_invoice_items_lab_order_id_unique",
                table: "invoice_items");

            migrationBuilder.DeleteData(
                table: "appointment_statuses",
                keyColumn: "id",
                keyValue: 11);

            migrationBuilder.DropColumn(
                name: "is_incident",
                table: "schedule_exceptions");

            migrationBuilder.DropColumn(
                name: "is_urgent",
                table: "schedule_exceptions");

            migrationBuilder.DropColumn(
                name: "accepted_at",
                table: "lab_orders");

            migrationBuilder.DropColumn(
                name: "accepted_by",
                table: "lab_orders");

            migrationBuilder.DropColumn(
                name: "not_performed_at",
                table: "lab_orders");

            migrationBuilder.DropColumn(
                name: "not_performed_by",
                table: "lab_orders");

            migrationBuilder.DropColumn(
                name: "not_performed_reason",
                table: "lab_orders");

            migrationBuilder.DropColumn(
                name: "lab_order_id",
                table: "invoice_items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_exceptions_status",
                table: "schedule_exceptions",
                sql: "status IN ('PENDING','APPROVED','REJECTED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lab_orders_status",
                table: "lab_orders",
                sql: "status IN ('PENDING','COMPLETED')");
        }
    }
}
