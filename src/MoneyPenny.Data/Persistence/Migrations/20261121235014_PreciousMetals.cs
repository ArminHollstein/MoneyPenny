using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PreciousMetals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Securities_Isin",
                table: "Securities");

            migrationBuilder.AddColumn<long>(
                name: "FineWeightGrams",
                table: "Securities",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Metal",
                table: "Securities",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Securities_Isin",
                table: "Securities",
                column: "Isin",
                unique: true,
                filter: "Isin <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Securities_Isin",
                table: "Securities");

            migrationBuilder.DropColumn(
                name: "FineWeightGrams",
                table: "Securities");

            migrationBuilder.DropColumn(
                name: "Metal",
                table: "Securities");

            migrationBuilder.CreateIndex(
                name: "IX_Securities_Isin",
                table: "Securities",
                column: "Isin",
                unique: true);
        }
    }
}
