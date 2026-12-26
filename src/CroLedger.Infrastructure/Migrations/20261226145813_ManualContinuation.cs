using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CroLedger.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ManualContinuation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ManualConfirmedAt",
                table: "invoice_sequences",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ManualPrevious",
                table: "invoice_sequences",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ManualSuffix",
                table: "invoice_sequences",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManualConfirmedAt",
                table: "invoice_sequences");

            migrationBuilder.DropColumn(
                name: "ManualPrevious",
                table: "invoice_sequences");

            migrationBuilder.DropColumn(
                name: "ManualSuffix",
                table: "invoice_sequences");
        }
    }
}
