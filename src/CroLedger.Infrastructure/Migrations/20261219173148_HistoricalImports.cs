using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HistoricalImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "import_applications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Oib = table.Column<string>(type: "text", nullable: false),
                    Cutover = table.Column<DateOnly>(type: "date", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReversalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversalReason = table.Column<string>(type: "text", nullable: true),
                    ReversedBy = table.Column<string>(type: "text", nullable: true),
                    ReversedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_applications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_import_applications_import_batches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "import_batches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Digest = table.Column<string>(type: "text", nullable: false),
                    Original = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "historical_invoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Identity = table.Column<string>(type: "text", nullable: false),
                    Number = table.Column<string>(type: "text", nullable: false),
                    Issued = table.Column<DateOnly>(type: "date", nullable: false),
                    Customer = table.Column<string>(type: "text", nullable: false),
                    Data = table.Column<string>(type: "text", nullable: false),
                    Paid = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_historical_invoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_historical_invoices_import_applications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "import_applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_openings",
                columns: table => new
                {
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Identity = table.Column<string>(type: "text", nullable: false),
                    Account = table.Column<string>(type: "text", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    On = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_openings", x => new { x.ApplicationId, x.Identity });
                    table.ForeignKey(
                        name: "FK_import_openings_import_applications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "import_applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_series",
                columns: table => new
                {
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Series = table.Column<string>(type: "text", nullable: false),
                    Suffix = table.Column<string>(type: "text", nullable: false),
                    Last = table.Column<int>(type: "integer", nullable: false),
                    Previous = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_series", x => x.ApplicationId);
                    table.ForeignKey(
                        name: "FK_import_series_import_applications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "import_applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_document_links",
                columns: table => new
                {
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Identity = table.Column<string>(type: "text", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_document_links", x => new { x.BatchId, x.Identity, x.DocumentId });
                    table.ForeignKey(
                        name: "FK_import_document_links_import_batches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "import_batches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_import_document_links_import_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "import_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_historical_invoices_ApplicationId_Identity",
                table: "historical_invoices",
                columns: new[] { "ApplicationId", "Identity" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_historical_invoices_Number_Issued",
                table: "historical_invoices",
                columns: new[] { "Number", "Issued" });

            migrationBuilder.CreateIndex(
                name: "IX_import_applications_BatchId",
                table: "import_applications",
                column: "BatchId",
                unique: true,
                filter: "\"ReversalId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_import_applications_ReversalId",
                table: "import_applications",
                column: "ReversalId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_document_links_DocumentId",
                table: "import_document_links",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_import_documents_Digest",
                table: "import_documents",
                column: "Digest",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM import_applications) OR EXISTS (SELECT 1 FROM import_documents) THEN
                        RAISE EXCEPTION 'Historical imports require the current schema';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "historical_invoices");

            migrationBuilder.DropTable(
                name: "import_document_links");

            migrationBuilder.DropTable(
                name: "import_openings");

            migrationBuilder.DropTable(
                name: "import_series");

            migrationBuilder.DropTable(
                name: "import_documents");

            migrationBuilder.DropTable(
                name: "import_applications");
        }
    }
}
