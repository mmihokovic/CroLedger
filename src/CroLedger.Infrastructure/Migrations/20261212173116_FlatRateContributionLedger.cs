using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FlatRateContributionLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "flat_rate_contribution_periods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    SnapshotJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flat_rate_contribution_periods", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_flat_rate_contribution_periods_Year_Month_Version",
                table: "flat_rate_contribution_periods",
                columns: new[] { "Year", "Month", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM flat_rate_contribution_periods) THEN
                        RAISE EXCEPTION 'Contribution history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "flat_rate_contribution_periods");
        }
    }
}
