using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <summary>
    /// Ohne Schemaänderung: markiert die Umstellung auf eine Aufteilungszeile je Bon-Position. Ist sie beim Entsperren offen,
    /// teilt <c>ReceiptBookingResplit</c> danach alle Buchungen mit Kassenbon neu auf.
    /// </summary>
    public partial class SplitReceiptBookingsPerPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
