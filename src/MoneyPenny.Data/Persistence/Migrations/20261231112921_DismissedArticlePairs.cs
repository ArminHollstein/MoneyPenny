using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DismissedArticlePairs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DismissedArticlePairs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FirstArticleId = table.Column<int>(type: "INTEGER", nullable: false),
                    SecondArticleId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DismissedArticlePairs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DismissedArticlePairs_Articles_FirstArticleId",
                        column: x => x.FirstArticleId,
                        principalTable: "Articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DismissedArticlePairs_Articles_SecondArticleId",
                        column: x => x.SecondArticleId,
                        principalTable: "Articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DismissedArticlePairs_FirstArticleId_SecondArticleId",
                table: "DismissedArticlePairs",
                columns: new[] { "FirstArticleId", "SecondArticleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DismissedArticlePairs_SecondArticleId",
                table: "DismissedArticlePairs",
                column: "SecondArticleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DismissedArticlePairs");
        }
    }
}
