using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Adjusted",
                table: "invoices",
                type: "numeric(20,2)",
                precision: 20,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "invoice_adjustments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Document = table.Column<string>(type: "text", nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: true),
                    Entry = table.Column<string>(type: "text", nullable: true),
                    CreditId = table.Column<Guid>(type: "uuid", nullable: true),
                    Request = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Correction = table.Column<string>(type: "text", nullable: true),
                    CorrectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CorrectedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_adjustments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_invoice_adjustments_invoice_adjustments_CreditId",
                        column: x => x.CreditId,
                        principalTable: "invoice_adjustments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_adjustments_invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_adjustments_standalone_receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "standalone_receipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_adjustments_statement_entries_Entry",
                        column: x => x.Entry,
                        principalTable: "statement_entries",
                        principalColumn: "Identity",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_adjustments_CreditId",
                table: "invoice_adjustments",
                column: "CreditId");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_adjustments_Document",
                table: "invoice_adjustments",
                column: "Document",
                unique: true,
                filter: "\"CorrectedAt\" IS NULL AND \"Kind\" = 'credit'");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_adjustments_Entry",
                table: "invoice_adjustments",
                column: "Entry",
                unique: true,
                filter: "\"CorrectedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_adjustments_InvoiceId",
                table: "invoice_adjustments",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_adjustments_ReceiptId",
                table: "invoice_adjustments",
                column: "ReceiptId",
                unique: true,
                filter: "\"CorrectedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM invoice_adjustments) THEN
                        RAISE EXCEPTION 'Invoice adjustment history requires the current schema.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "invoice_adjustments");

            migrationBuilder.DropColumn(
                name: "Adjusted",
                table: "invoices");
        }
    }
}
