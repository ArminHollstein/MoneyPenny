using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImportBatchLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ImportBatchId",
                table: "BalanceCheckpoints",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BalanceCheckpoints_ImportBatchId",
                table: "BalanceCheckpoints",
                column: "ImportBatchId");

            migrationBuilder.AddForeignKey(
                name: "FK_BalanceCheckpoints_ImportBatches_ImportBatchId",
                table: "BalanceCheckpoints",
                column: "ImportBatchId",
                principalTable: "ImportBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BalanceCheckpoints_ImportBatches_ImportBatchId",
                table: "BalanceCheckpoints");

            migrationBuilder.DropIndex(
                name: "IX_BalanceCheckpoints_ImportBatchId",
                table: "BalanceCheckpoints");

            migrationBuilder.DropColumn(
                name: "ImportBatchId",
                table: "BalanceCheckpoints");
        }
    }
}
