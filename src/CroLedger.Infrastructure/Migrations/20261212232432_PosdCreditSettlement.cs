using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PosdCreditSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CreditMovementKind",
                table: "flat_rate_advance_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Destination",
                table: "flat_rate_advance_payments",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "posd_credit_confirmations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PosdReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    AsOf = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountEur = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_posd_credit_confirmations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_posd_credit_confirmations_flat_rate_reports_PosdReportId",
                        column: x => x.PosdReportId,
                        principalTable: "flat_rate_reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_flat_rate_tax_credit_movement",
                table: "flat_rate_advance_payments",
                sql: "(\"CreditMovementKind\" IS NULL AND \"Destination\" IS NULL)\nOR (\"CreditMovementKind\" IS NOT NULL AND \"PosdReportId\" IS NOT NULL AND (\n    (\"CreditMovementKind\" = 1 AND \"Destination\" IS NULL)\n    OR (\"CreditMovementKind\" = 2 AND \"Destination\" IS NOT NULL AND \"BankReference\" IS NULL)\n))");

            migrationBuilder.CreateIndex(
                name: "IX_posd_credit_confirmations_PosdReportId_Version",
                table: "posd_credit_confirmations",
                columns: new[] { "PosdReportId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM posd_credit_confirmations) OR
                        EXISTS (SELECT 1 FROM flat_rate_advance_payments WHERE "CreditMovementKind" IS NOT NULL) THEN
                        RAISE EXCEPTION 'PO-SD credit history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "posd_credit_confirmations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_flat_rate_tax_credit_movement",
                table: "flat_rate_advance_payments");

            migrationBuilder.DropColumn(
                name: "CreditMovementKind",
                table: "flat_rate_advance_payments");

            migrationBuilder.DropColumn(
                name: "Destination",
                table: "flat_rate_advance_payments");
        }
    }
}
