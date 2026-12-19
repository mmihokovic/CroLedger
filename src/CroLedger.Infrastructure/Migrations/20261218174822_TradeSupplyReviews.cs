using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TradeSupplyReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trade_supply_reviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trade_supply_reviews", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trade_supply_reviews_Year_Version",
                table: "trade_supply_reviews",
                columns: new[] { "Year", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM trade_supply_reviews) THEN
                        RAISE EXCEPTION 'Supply reviews require the current schema';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "trade_supply_reviews");
        }
    }
}
