using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Oki.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase9aPitLinearRate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PitLinearRate",
                table: "TaxYearConfigs",
                type: "TEXT",
                nullable: false,
                defaultValue: 0.19m);

            migrationBuilder.UpdateData(
                table: "TaxYearConfigs",
                keyColumn: "Year",
                keyValue: 2026,
                column: "PitLinearRate",
                value: 0.19m);

            migrationBuilder.UpdateData(
                table: "TaxYearConfigs",
                keyColumn: "Year",
                keyValue: 2027,
                column: "PitLinearRate",
                value: 0.19m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PitLinearRate",
                table: "TaxYearConfigs");
        }
    }
}
