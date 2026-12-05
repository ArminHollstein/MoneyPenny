using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SavingsPlanSkips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SavingsPlanSkips",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SavingsPlanId = table.Column<int>(type: "INTEGER", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavingsPlanSkips", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavingsPlanSkips_SavingsPlans_SavingsPlanId",
                        column: x => x.SavingsPlanId,
                        principalTable: "SavingsPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SavingsPlanSkips_SavingsPlanId_DueDate",
                table: "SavingsPlanSkips",
                columns: new[] { "SavingsPlanId", "DueDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SavingsPlanSkips");
        }
    }
}
