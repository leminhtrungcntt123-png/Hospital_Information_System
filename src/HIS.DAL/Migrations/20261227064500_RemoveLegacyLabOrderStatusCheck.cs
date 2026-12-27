using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HIS.DAL.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227064500_RemoveLegacyLabOrderStatusCheck")]
public sealed class RemoveLegacyLabOrderStatusCheck : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Some databases still have an inline two-state CHECK alongside the EF constraint.
        migrationBuilder.Sql("""
            DO $repair$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conrelid = 'public.lab_orders'::regclass
                      AND conname = 'ck_lab_orders_status'
                      AND contype = 'c' AND convalidated
                ) THEN
                    RAISE EXCEPTION 'Expected validated ck_lab_orders_status on public.lab_orders';
                END IF;

                ALTER TABLE public.lab_orders
                    DROP CONSTRAINT IF EXISTS lab_orders_status_check;
            END
            $repair$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The previous EF model already supports all four states. Restoring the
        // out-of-model CHECK would reject valid IN_PROGRESS and NOT_PERFORMED rows.
    }
}
