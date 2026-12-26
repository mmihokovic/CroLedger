using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SplitBankReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_standalone_receipts_RevolutTransactionId",
                table: "standalone_receipts");

            migrationBuilder.DropIndex(
                name: "IX_payments_RevolutTransactionId",
                table: "payments");

            migrationBuilder.CreateTable(
                name: "bank_allocation_requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BankId = table.Column<Guid>(type: "uuid", nullable: false),
                    Command = table.Column<string>(type: "text", nullable: false),
                    Result = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_allocation_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_allocation_requests_revolut_gbp_transactions_BankId",
                        column: x => x.BankId,
                        principalTable: "revolut_gbp_transactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_RevolutTransactionId",
                table: "standalone_receipts",
                column: "RevolutTransactionId",
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_RevolutTransactionId",
                table: "payments",
                column: "RevolutTransactionId",
                filter: "\"RevolutTransactionId\" IS NOT NULL AND \"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_bank_allocation_requests_BankId",
                table: "bank_allocation_requests",
                column: "BankId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM bank_allocation_requests) THEN
                        RAISE EXCEPTION 'Bank allocation history requires the current schema.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "bank_allocation_requests");

            migrationBuilder.DropIndex(
                name: "IX_standalone_receipts_RevolutTransactionId",
                table: "standalone_receipts");

            migrationBuilder.DropIndex(
                name: "IX_payments_RevolutTransactionId",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_RevolutTransactionId",
                table: "standalone_receipts",
                column: "RevolutTransactionId",
                unique: true,
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_RevolutTransactionId",
                table: "payments",
                column: "RevolutTransactionId",
                unique: true,
                filter: "\"RevolutTransactionId\" IS NOT NULL AND \"ReversalId\" IS NULL");
        }
    }
}
