using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TradeFiscalisation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Failed",
                table: "company_fiscal_evidence",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceiptId",
                table: "company_fiscal_evidence",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Channel",
                table: "company_electronic_invoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "trade_sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "text", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false),
                    Digest = table.Column<string>(type: "text", nullable: false),
                    Original = table.Column<byte[]>(type: "bytea", nullable: false),
                    Jir = table.Column<Guid>(type: "uuid", nullable: true),
                    Confirmation = table.Column<string>(type: "text", nullable: true),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trade_sales", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_company_fiscal_evidence_ReceiptId",
                table: "company_fiscal_evidence",
                column: "ReceiptId",
                unique: true,
                filter: "\"Failed\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_trade_sales_Jir",
                table: "trade_sales",
                column: "Jir",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trade_sales_Year_Number",
                table: "trade_sales",
                columns: new[] { "Year", "Number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_company_fiscal_evidence_standalone_receipts_ReceiptId",
                table: "company_fiscal_evidence",
                column: "ReceiptId",
                principalTable: "standalone_receipts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM trade_sales)
                        OR EXISTS (SELECT 1 FROM company_fiscal_evidence WHERE "Failed" OR "ReceiptId" IS NOT NULL)
                        OR EXISTS (SELECT 1 FROM company_electronic_invoices WHERE "Channel" <> 0) THEN
                        RAISE EXCEPTION 'Trade fiscal evidence requires the current schema';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_company_fiscal_evidence_standalone_receipts_ReceiptId",
                table: "company_fiscal_evidence");

            migrationBuilder.DropTable(
                name: "trade_sales");

            migrationBuilder.DropIndex(
                name: "IX_company_fiscal_evidence_ReceiptId",
                table: "company_fiscal_evidence");

            migrationBuilder.DropColumn(
                name: "Failed",
                table: "company_fiscal_evidence");

            migrationBuilder.DropColumn(
                name: "ReceiptId",
                table: "company_fiscal_evidence");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "company_electronic_invoices");
        }
    }
}
