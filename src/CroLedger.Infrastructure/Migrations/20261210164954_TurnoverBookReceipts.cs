using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TurnoverBookReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_InvoiceId_BankReference",
                table: "payments");

            migrationBuilder.AddColumn<Guid>(
                name: "ReversalId",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "receipt_reversals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_reversals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "standalone_receipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    EuroPerUnit = table.Column<decimal>(type: "numeric(12,8)", precision: 12, scale: 8, nullable: false),
                    EuroAmount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    RateDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RateEvidence = table.Column<string>(type: "text", nullable: true),
                    DocumentNumber = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    Treatment = table.Column<int>(type: "integer", nullable: false),
                    ExclusionReason = table.Column<string>(type: "text", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false),
                    ReversalId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standalone_receipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_standalone_receipts_receipt_reversals_ReversalId",
                        column: x => x.ReversalId,
                        principalTable: "receipt_reversals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_payments_InvoiceId_BankReference",
                table: "payments",
                columns: new[] { "InvoiceId", "BankReference" },
                unique: true,
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_ReversalId",
                table: "payments",
                column: "ReversalId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_Channel_Reference",
                table: "standalone_receipts",
                columns: new[] { "Channel", "Reference" },
                unique: true,
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_ReceivedOn",
                table: "standalone_receipts",
                column: "ReceivedOn");

            migrationBuilder.CreateIndex(
                name: "IX_standalone_receipts_ReversalId",
                table: "standalone_receipts",
                column: "ReversalId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_payments_receipt_reversals_ReversalId",
                table: "payments",
                column: "ReversalId",
                principalTable: "receipt_reversals",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM standalone_receipts) OR EXISTS (SELECT 1 FROM receipt_reversals) THEN
                        RAISE EXCEPTION 'KPR history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_payments_receipt_reversals_ReversalId",
                table: "payments");

            migrationBuilder.DropTable(
                name: "standalone_receipts");

            migrationBuilder.DropTable(
                name: "receipt_reversals");

            migrationBuilder.DropIndex(
                name: "IX_payments_InvoiceId_BankReference",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_ReversalId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ReversalId",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "IX_payments_InvoiceId_BankReference",
                table: "payments",
                columns: new[] { "InvoiceId", "BankReference" },
                unique: true);
        }
    }
}
