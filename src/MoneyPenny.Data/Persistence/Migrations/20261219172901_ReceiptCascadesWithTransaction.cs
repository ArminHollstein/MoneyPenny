using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptCascadesWithTransaction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_Transactions_TransactionId",
                table: "Receipts");

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_Transactions_TransactionId",
                table: "Receipts",
                column: "TransactionId",
                principalTable: "Transactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_Transactions_TransactionId",
                table: "Receipts");

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_Transactions_TransactionId",
                table: "Receipts",
                column: "TransactionId",
                principalTable: "Transactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
