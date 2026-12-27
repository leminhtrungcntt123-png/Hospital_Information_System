using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HIS.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogAndBedNonNegativePriceConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_services_price_non_negative",
                table: "services",
                sql: "price >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_medications_price_non_negative",
                table: "medications",
                sql: "price >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_inpatient_beds_daily_rate_non_negative",
                table: "inpatient_beds",
                sql: "daily_rate >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_services_price_non_negative",
                table: "services");

            migrationBuilder.DropCheckConstraint(
                name: "ck_medications_price_non_negative",
                table: "medications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_inpatient_beds_daily_rate_non_negative",
                table: "inpatient_beds");
        }
    }
}
