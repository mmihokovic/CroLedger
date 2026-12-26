using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BankDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bank_decisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Identity = table.Column<string>(type: "text", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    BankId = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Pair = table.Column<string>(type: "text", nullable: true),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Superseded = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_decisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bank_decisions_statement_entries_Identity",
                        column: x => x.Identity,
                        principalTable: "statement_entries",
                        principalColumn: "Identity",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bank_decisions_Currency_BankId",
                table: "bank_decisions",
                columns: new[] { "Currency", "BankId" });

            migrationBuilder.CreateIndex(
                name: "IX_bank_decisions_Identity",
                table: "bank_decisions",
                column: "Identity",
                unique: true,
                filter: "\"Superseded\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM bank_decisions) THEN
                        RAISE EXCEPTION 'Bank review history requires the current schema.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "bank_decisions");
        }
    }
}
