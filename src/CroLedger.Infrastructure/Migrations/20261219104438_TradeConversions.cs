using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TradeConversions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trade_conversions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Oib = table.Column<string>(type: "text", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    BooksFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    VatFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ProfileVersion = table.Column<int>(type: "integer", nullable: false),
                    PackageVersion = table.Column<int>(type: "integer", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trade_conversions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "trade_transfer_movements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Oib = table.Column<string>(type: "text", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    On = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: true),
                    Request = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trade_transfer_movements", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trade_conversions_Oib_Year",
                table: "trade_conversions",
                columns: new[] { "Oib", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trade_transfer_movements_Oib_Reference",
                table: "trade_transfer_movements",
                columns: new[] { "Oib", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trade_transfer_movements_ReceiptId",
                table: "trade_transfer_movements",
                column: "ReceiptId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM trade_conversions) OR EXISTS (SELECT 1 FROM trade_transfer_movements) THEN
                        RAISE EXCEPTION 'Conversion records require the current schema';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "trade_conversions");

            migrationBuilder.DropTable(
                name: "trade_transfer_movements");
        }
    }
}
