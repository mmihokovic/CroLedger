using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FlatRateAdvanceLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "flat_rate_advance_assessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Quarter = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountEur = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flat_rate_advance_assessments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "flat_rate_advance_payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Quarter = table.Column<int>(type: "integer", nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountEur = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    PkkReference = table.Column<string>(type: "text", nullable: false),
                    PkkReferenceKey = table.Column<string>(type: "text", nullable: false),
                    BankReference = table.Column<string>(type: "text", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false),
                    CorrectionJson = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flat_rate_advance_payments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_flat_rate_advance_assessments_Year_Quarter_Version",
                table: "flat_rate_advance_assessments",
                columns: new[] { "Year", "Quarter", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_flat_rate_advance_payments_PkkReferenceKey",
                table: "flat_rate_advance_payments",
                column: "PkkReferenceKey",
                unique: true,
                filter: "\"CorrectionJson\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_flat_rate_advance_payments_Year_Quarter",
                table: "flat_rate_advance_payments",
                columns: new[] { "Year", "Quarter" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM flat_rate_advance_assessments) OR EXISTS (SELECT 1 FROM flat_rate_advance_payments) THEN
                        RAISE EXCEPTION 'Flat-rate advance history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "flat_rate_advance_assessments");

            migrationBuilder.DropTable(
                name: "flat_rate_advance_payments");
        }
    }
}
