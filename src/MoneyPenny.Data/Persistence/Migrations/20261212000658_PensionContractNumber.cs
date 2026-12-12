using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PensionContractNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContractNumber",
                table: "Accounts",
                type: "TEXT",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContractNumber",
                table: "Accounts");
        }
    }
}
