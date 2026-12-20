using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FlatRateTaxReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "flat_rate_reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedBy = table.Column<string>(type: "text", nullable: false),
                    SnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    Xml = table.Column<byte[]>(type: "bytea", nullable: false),
                    FilingJson = table.Column<string>(type: "jsonb", nullable: true),
                    FilingBytes = table.Column<byte[]>(type: "bytea", nullable: true),
                    FilingRecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FilingRecordedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flat_rate_reports", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_flat_rate_reports_Year_SavedAt",
                table: "flat_rate_reports",
                columns: new[] { "Year", "SavedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "flat_rate_reports");
        }
    }
}
