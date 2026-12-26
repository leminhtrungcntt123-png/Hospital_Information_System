using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "department_type",
                table: "departments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "CLINICAL");

            migrationBuilder.Sql(
                "UPDATE departments SET department_type = 'PARACLINICAL' WHERE name ILIKE '%Cận lâm sàng%';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "department_type",
                table: "departments");
        }
    }
}
