using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompanyAccounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "book_accounts",
                columns: table => new
                {
                    Code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Purpose = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_book_accounts", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "company_bank_statements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    OpeningBalance = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    ClosingBalance = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    FirstDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Csv = table.Column<string>(type: "text", nullable: false),
                    CsvSha256 = table.Column<string>(type: "text", nullable: false),
                    ImportedBy = table.Column<string>(type: "text", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_bank_statements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "company_open_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Partner = table.Column<string>(type: "text", nullable: false),
                    PartnerIdentifier = table.Column<string>(type: "text", nullable: false),
                    Number = table.Column<string>(type: "text", nullable: false),
                    DocumentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AccountingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    OriginalEuro = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    NetEuro = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    VatEuro = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    DeductibleVatEuro = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: true),
                    OpenAmount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    OpenEuro = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    SettledThrough = table.Column<DateOnly>(type: "date", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    DocumentName = table.Column<string>(type: "text", nullable: true),
                    DocumentContent = table.Column<byte[]>(type: "bytea", nullable: true),
                    ChannelReference = table.Column<string>(type: "text", nullable: true),
                    FiscalisationReference = table.Column<string>(type: "text", nullable: true),
                    InputSha256 = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_open_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_open_items_invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Username = table.Column<string>(type: "text", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "journal_entries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    PostedBy = table.Column<string>(type: "text", nullable: false),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "company_bank_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StatementId = table.Column<Guid>(type: "uuid", nullable: false),
                    TransactionId = table.Column<string>(type: "text", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    MatchJson = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_bank_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_bank_lines_company_bank_statements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "company_bank_statements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_bank_lines_journal_entries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "journal_lines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Account = table.Column<string>(type: "character varying(12)", nullable: false),
                    Debit = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Credit = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    OpenItemId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_lines", x => x.Id);
                    table.CheckConstraint("journal_line_one_side", "(\"Debit\" > 0 AND \"Credit\" = 0) OR (\"Debit\" = 0 AND \"Credit\" > 0)");
                    table.ForeignKey(
                        name: "FK_journal_lines_book_accounts_Account",
                        column: x => x.Account,
                        principalTable: "book_accounts",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_lines_company_open_items_OpenItemId",
                        column: x => x.OpenItemId,
                        principalTable: "company_open_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_lines_journal_entries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_company_bank_lines_EntryId",
                table: "company_bank_lines",
                column: "EntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_bank_lines_StatementId",
                table: "company_bank_lines",
                column: "StatementId");

            migrationBuilder.CreateIndex(
                name: "IX_company_bank_lines_TransactionId",
                table: "company_bank_lines",
                column: "TransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_bank_statements_CsvSha256",
                table: "company_bank_statements",
                column: "CsvSha256",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_bank_statements_Reference",
                table: "company_bank_statements",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_bank_statements_Sequence",
                table: "company_bank_statements",
                column: "Sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_open_items_InvoiceId",
                table: "company_open_items",
                column: "InvoiceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_open_items_Kind_PartnerIdentifier_Number",
                table: "company_open_items",
                columns: new[] { "Kind", "PartnerIdentifier", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_company_users_Username",
                table: "company_users",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_Date",
                table: "journal_entries",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_Kind_SourceId",
                table: "journal_entries",
                columns: new[] { "Kind", "SourceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_Account",
                table: "journal_lines",
                column: "Account");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_EntryId",
                table: "journal_lines",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_OpenItemId",
                table: "journal_lines",
                column: "OpenItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_bank_lines");

            migrationBuilder.DropTable(
                name: "company_users");

            migrationBuilder.DropTable(
                name: "journal_lines");

            migrationBuilder.DropTable(
                name: "company_bank_statements");

            migrationBuilder.DropTable(
                name: "book_accounts");

            migrationBuilder.DropTable(
                name: "company_open_items");

            migrationBuilder.DropTable(
                name: "journal_entries");
        }
    }
}
