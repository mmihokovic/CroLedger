using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompanyOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiptSnapshot",
                table: "company_open_items",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "VatDate",
                table: "company_open_items",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VatRate",
                table: "company_open_items",
                type: "numeric(20,2)",
                precision: 20,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "company_annual_closes",
                columns: table => new
                {
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Report = table.Column<string>(type: "jsonb", nullable: false),
                    Decisions = table.Column<string>(type: "jsonb", nullable: false),
                    TaxJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosingJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReserveJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedBy = table.Column<string>(type: "text", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_annual_closes", x => x.Year);
                });

            migrationBuilder.CreateTable(
                name: "company_assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    AcquisitionEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetAccount = table.Column<string>(type: "text", nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Accumulated = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    DepreciatedThrough = table.Column<DateOnly>(type: "date", nullable: true),
                    DisposedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DisposalEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_assets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_assets_journal_entries_AcquisitionEntryId",
                        column: x => x.AcquisitionEntryId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_assets_journal_entries_DisposalEntryId",
                        column: x => x.DisposalEntryId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_electronic_invoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Direction = table.Column<int>(type: "integer", nullable: false),
                    Route = table.Column<int>(type: "integer", nullable: false),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IssueYear = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "text", nullable: false),
                    SupplierOib = table.Column<string>(type: "text", nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    OriginalXml = table.Column<byte[]>(type: "bytea", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_electronic_invoices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "company_payroll_people",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Oib = table.Column<string>(type: "text", nullable: false),
                    Profile = table.Column<string>(type: "jsonb", nullable: false),
                    UpdatedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_payroll_people", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "company_payroll_runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    JournalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReversalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Document = table.Column<string>(type: "jsonb", nullable: false),
                    InputDigest = table.Column<string>(type: "text", nullable: false),
                    PostedBy = table.Column<string>(type: "text", nullable: false),
                    FiledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    FilingReference = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_payroll_runs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_payroll_runs_journal_entries_JournalId",
                        column: x => x.JournalId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_payroll_runs_journal_entries_ReversalId",
                        column: x => x.ReversalId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_stock_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    UpdatedOn = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_stock_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "company_annual_filings",
                columns: table => new
                {
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Purpose = table.Column<int>(type: "integer", nullable: false),
                    AcceptedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    FileName = table.Column<string>(type: "text", nullable: false),
                    Original = table.Column<byte[]>(type: "bytea", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_annual_filings", x => new { x.Year, x.Purpose });
                    table.ForeignKey(
                        name: "FK_company_annual_filings_company_annual_closes_Year",
                        column: x => x.Year,
                        principalTable: "company_annual_closes",
                        principalColumn: "Year",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_depreciation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetCode = table.Column<string>(type: "text", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    JournalId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_depreciation", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_depreciation_company_assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "company_assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_depreciation_journal_entries_JournalId",
                        column: x => x.JournalId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_fiscal_evidence",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    EventOn = table.Column<DateOnly>(type: "date", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    BankLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedBy = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_fiscal_evidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_fiscal_evidence_company_bank_lines_BankLineId",
                        column: x => x.BankLineId,
                        principalTable: "company_bank_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_fiscal_evidence_company_electronic_invoices_Invoice~",
                        column: x => x.InvoiceId,
                        principalTable: "company_electronic_invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_stock_movements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    QuantityChange = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    ValueChange = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    Signature = table.Column<string>(type: "text", nullable: false),
                    JournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_stock_movements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_stock_movements_company_stock_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "company_stock_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_stock_movements_journal_entries_JournalId",
                        column: x => x.JournalId,
                        principalTable: "journal_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_company_assets_AcquisitionEntryId",
                table: "company_assets",
                column: "AcquisitionEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_company_assets_Code",
                table: "company_assets",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_assets_DisposalEntryId",
                table: "company_assets",
                column: "DisposalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_company_depreciation_AssetId_Month",
                table: "company_depreciation",
                columns: new[] { "AssetId", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_depreciation_JournalId",
                table: "company_depreciation",
                column: "JournalId");

            migrationBuilder.CreateIndex(
                name: "IX_company_electronic_invoices_Direction_SupplierOib_IssueYear~",
                table: "company_electronic_invoices",
                columns: new[] { "Direction", "SupplierOib", "IssueYear", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_fiscal_evidence_BankLineId",
                table: "company_fiscal_evidence",
                column: "BankLineId");

            migrationBuilder.CreateIndex(
                name: "IX_company_fiscal_evidence_InvoiceId_Action_BankLineId",
                table: "company_fiscal_evidence",
                columns: new[] { "InvoiceId", "Action", "BankLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_company_payroll_people_Oib",
                table: "company_payroll_people",
                column: "Oib",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_payroll_runs_JournalId",
                table: "company_payroll_runs",
                column: "JournalId");

            migrationBuilder.CreateIndex(
                name: "IX_company_payroll_runs_ReversalId",
                table: "company_payroll_runs",
                column: "ReversalId");

            migrationBuilder.CreateIndex(
                name: "IX_company_payroll_runs_Year_Month",
                table: "company_payroll_runs",
                columns: new[] { "Year", "Month" },
                unique: true,
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_company_stock_items_Code",
                table: "company_stock_items",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_stock_movements_ItemId_Date",
                table: "company_stock_movements",
                columns: new[] { "ItemId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_company_stock_movements_JournalId",
                table: "company_stock_movements",
                column: "JournalId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_annual_filings");

            migrationBuilder.DropTable(
                name: "company_depreciation");

            migrationBuilder.DropTable(
                name: "company_fiscal_evidence");

            migrationBuilder.DropTable(
                name: "company_payroll_people");

            migrationBuilder.DropTable(
                name: "company_payroll_runs");

            migrationBuilder.DropTable(
                name: "company_stock_movements");

            migrationBuilder.DropTable(
                name: "company_annual_closes");

            migrationBuilder.DropTable(
                name: "company_assets");

            migrationBuilder.DropTable(
                name: "company_electronic_invoices");

            migrationBuilder.DropTable(
                name: "company_stock_items");

            migrationBuilder.DropColumn(
                name: "ReceiptSnapshot",
                table: "company_open_items");

            migrationBuilder.DropColumn(
                name: "VatDate",
                table: "company_open_items");

            migrationBuilder.DropColumn(
                name: "VatRate",
                table: "company_open_items");
        }
    }
}
