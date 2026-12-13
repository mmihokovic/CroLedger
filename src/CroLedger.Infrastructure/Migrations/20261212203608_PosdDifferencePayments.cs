using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PosdDifferencePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Quarter",
                table: "flat_rate_advance_payments",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<Guid>(
                name: "PosdReportId",
                table: "flat_rate_advance_payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_flat_rate_advance_payments_PosdReportId",
                table: "flat_rate_advance_payments",
                column: "PosdReportId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_flat_rate_tax_payment_allocation",
                table: "flat_rate_advance_payments",
                sql: "(\"Quarter\" IS NOT NULL AND \"Quarter\" BETWEEN 1 AND 4 AND \"PosdReportId\" IS NULL)\nOR (\"Quarter\" IS NULL AND \"PosdReportId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_flat_rate_advance_payments_flat_rate_reports_PosdReportId",
                table: "flat_rate_advance_payments",
                column: "PosdReportId",
                principalTable: "flat_rate_reports",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM flat_rate_advance_payments WHERE "PosdReportId" IS NOT NULL) THEN
                        RAISE EXCEPTION 'PO-SD payment history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_flat_rate_advance_payments_flat_rate_reports_PosdReportId",
                table: "flat_rate_advance_payments");

            migrationBuilder.DropIndex(
                name: "IX_flat_rate_advance_payments_PosdReportId",
                table: "flat_rate_advance_payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_flat_rate_tax_payment_allocation",
                table: "flat_rate_advance_payments");

            migrationBuilder.DropColumn(
                name: "PosdReportId",
                table: "flat_rate_advance_payments");

            migrationBuilder.AlterColumn<int>(
                name: "Quarter",
                table: "flat_rate_advance_payments",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
