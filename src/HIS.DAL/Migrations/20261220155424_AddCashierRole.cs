using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddCashierRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "code", "description", "name" },
                values: new object[] { 6, "CASHIER", null, "Thu ngân / Kế toán" });

            migrationBuilder.Sql(
                "UPDATE accounts SET role_id = 6 WHERE LOWER(username) = 'ketoan' AND role_id = 4;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE accounts SET role_id = 4 WHERE LOWER(username) = 'ketoan' AND role_id = 6;");

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: 6);
        }
    }
}
