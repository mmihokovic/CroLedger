using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RevolutGbpStatements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RevolutTransactionId",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "revolut_gbp_transactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TransactionId = table.Column<string>(type: "text", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Reference = table.Column<string>(type: "text", nullable: true),
                    OriginalCurrency = table.Column<string>(type: "text", nullable: true),
                    AmountGbp = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    FeeGbp = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    TotalGbp = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    StatementSha256 = table.Column<string>(type: "text", nullable: false),
                    ImportedBy = table.Column<string>(type: "text", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_revolut_gbp_transactions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_payments_RevolutTransactionId",
                table: "payments",
                column: "RevolutTransactionId",
                unique: true,
                filter: "\"RevolutTransactionId\" IS NOT NULL AND \"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_revolut_gbp_transactions_ReceivedOn",
                table: "revolut_gbp_transactions",
                column: "ReceivedOn");

            migrationBuilder.CreateIndex(
                name: "IX_revolut_gbp_transactions_TransactionId",
                table: "revolut_gbp_transactions",
                column: "TransactionId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_payments_revolut_gbp_transactions_RevolutTransactionId",
                table: "payments",
                column: "RevolutTransactionId",
                principalTable: "revolut_gbp_transactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM revolut_gbp_transactions) THEN
                        RAISE EXCEPTION 'Revolut import history requires the current schema.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_payments_revolut_gbp_transactions_RevolutTransactionId",
                table: "payments");

            migrationBuilder.DropTable(
                name: "revolut_gbp_transactions");

            migrationBuilder.DropIndex(
                name: "IX_payments_RevolutTransactionId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "RevolutTransactionId",
                table: "payments");
        }
    }
}
