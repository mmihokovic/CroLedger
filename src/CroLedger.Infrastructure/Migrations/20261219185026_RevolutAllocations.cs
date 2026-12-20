using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RevolutAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "HistoricalInvoiceId",
                table: "standalone_receipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevolutTransactionId",
                table: "standalone_receipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PdfIdentity",
                table: "revolut_gbp_transactions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_HistoricalInvoiceId",
                table: "standalone_receipts",
                column: "HistoricalInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_RevolutTransactionId",
                table: "standalone_receipts",
                column: "RevolutTransactionId",
                unique: true,
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_revolut_gbp_transactions_PdfIdentity",
                table: "revolut_gbp_transactions",
                column: "PdfIdentity",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_revolut_gbp_transactions_statement_entries_PdfIdentity",
                table: "revolut_gbp_transactions",
                column: "PdfIdentity",
                principalTable: "statement_entries",
                principalColumn: "Identity",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_standalone_receipts_historical_invoices_HistoricalInvoiceId",
                table: "standalone_receipts",
                column: "HistoricalInvoiceId",
                principalTable: "historical_invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_standalone_receipts_revolut_gbp_transactions_RevolutTransac~",
                table: "standalone_receipts",
                column: "RevolutTransactionId",
                principalTable: "revolut_gbp_transactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM standalone_receipts WHERE "HistoricalInvoiceId" IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM revolut_gbp_transactions WHERE "PdfIdentity" IS NOT NULL)
                  THEN RAISE EXCEPTION 'Cannot remove Revolut allocation evidence';
                  END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_revolut_gbp_transactions_statement_entries_PdfIdentity",
                table: "revolut_gbp_transactions");

            migrationBuilder.DropForeignKey(
                name: "FK_standalone_receipts_historical_invoices_HistoricalInvoiceId",
                table: "standalone_receipts");

            migrationBuilder.DropForeignKey(
                name: "FK_standalone_receipts_revolut_gbp_transactions_RevolutTransac~",
                table: "standalone_receipts");

            migrationBuilder.DropIndex(
                name: "IX_standalone_receipts_HistoricalInvoiceId",
                table: "standalone_receipts");

            migrationBuilder.DropIndex(
                name: "IX_standalone_receipts_RevolutTransactionId",
                table: "standalone_receipts");

            migrationBuilder.DropIndex(
                name: "IX_revolut_gbp_transactions_PdfIdentity",
                table: "revolut_gbp_transactions");

            migrationBuilder.DropColumn(
                name: "HistoricalInvoiceId",
                table: "standalone_receipts");

            migrationBuilder.DropColumn(
                name: "RevolutTransactionId",
                table: "standalone_receipts");

            migrationBuilder.DropColumn(
                name: "PdfIdentity",
                table: "revolut_gbp_transactions");
        }
    }
}
