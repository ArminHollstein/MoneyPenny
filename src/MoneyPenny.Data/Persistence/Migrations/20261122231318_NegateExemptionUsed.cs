using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoneyPenny.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NegateExemptionUsed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Die ING druckt den verrechneten Betrag negativ; gespeichert wird der Verbrauch ab jetzt positiv.
            migrationBuilder.Sql("UPDATE SecurityTransactions SET ExemptionUsed = -ExemptionUsed WHERE ExemptionUsed < 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
