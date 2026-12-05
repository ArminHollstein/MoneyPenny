using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImportBatchOpening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PreviousOpeningBalance",
                table: "ImportBatches",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PreviousOpeningDate",
                table: "ImportBatches",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreviousOpeningBalance",
                table: "ImportBatches");

            migrationBuilder.DropColumn(
                name: "PreviousOpeningDate",
                table: "ImportBatches");
        }
    }
}
