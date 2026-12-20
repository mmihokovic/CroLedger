using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RevolutArchives : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "statement_archives",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Oib = table.Column<string>(type: "text", nullable: false),
                    Digest = table.Column<string>(type: "text", nullable: false),
                    Account = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Original = table.Column<byte[]>(type: "bytea", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_statement_archives", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "statement_entries",
                columns: table => new
                {
                    Identity = table.Column<string>(type: "text", nullable: false),
                    Fingerprint = table.Column<string>(type: "text", nullable: false),
                    ArchiveId = table.Column<Guid>(type: "uuid", nullable: false),
                    Account = table.Column<string>(type: "text", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    Format = table.Column<string>(type: "text", nullable: false),
                    On = table.Column<DateOnly>(type: "date", nullable: false),
                    Net = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Balance = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    Data = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_statement_entries", x => x.Identity);
                    table.ForeignKey(
                        name: "FK_statement_entries_statement_archives_ArchiveId",
                        column: x => x.ArchiveId,
                        principalTable: "statement_archives",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_statement_archives_Oib_Digest",
                table: "statement_archives",
                columns: new[] { "Oib", "Digest" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_statement_entries_Account_Currency_On",
                table: "statement_entries",
                columns: new[] { "Account", "Currency", "On" });

            migrationBuilder.CreateIndex(
                name: "IX_statement_entries_ArchiveId",
                table: "statement_entries",
                column: "ArchiveId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM statement_archives) THEN
                        RAISE EXCEPTION 'Bank statement originals require the current schema';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "statement_entries");

            migrationBuilder.DropTable(
                name: "statement_archives");
        }
    }
}
