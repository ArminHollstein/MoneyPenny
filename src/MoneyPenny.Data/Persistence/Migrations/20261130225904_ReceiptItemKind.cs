using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptItemKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ReceiptItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ReceiptItems");
        }
    }
}
