using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PosdFilingReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "posd_filing_reviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewedReportIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    ConfirmedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_posd_filing_reviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_posd_filing_reviews_flat_rate_reports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "flat_rate_reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_posd_filing_reviews_ReportId",
                table: "posd_filing_reviews",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_posd_filing_reviews_Year_Version",
                table: "posd_filing_reviews",
                columns: new[] { "Year", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM posd_filing_reviews) THEN
                        RAISE EXCEPTION 'PO-SD filing review history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "posd_filing_reviews");
        }
    }
}
