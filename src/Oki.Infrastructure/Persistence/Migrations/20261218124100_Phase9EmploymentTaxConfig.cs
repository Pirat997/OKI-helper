using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Oki.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase9EmploymentTaxConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "EmploymentKup",
                table: "TaxYearConfigs",
                type: "TEXT",
                nullable: false,
                defaultValue: 3000m);

            migrationBuilder.AddColumn<decimal>(
                name: "YoungReliefLimit",
                table: "TaxYearConfigs",
                type: "TEXT",
                nullable: false,
                defaultValue: 85528m);

            migrationBuilder.AddColumn<decimal>(
                name: "ZusAnnualCap",
                table: "TaxYearConfigs",
                type: "TEXT",
                nullable: false,
                defaultValue: 282600m);

            migrationBuilder.AddColumn<decimal>(
                name: "ZusPensionDisabilityRate",
                table: "TaxYearConfigs",
                type: "TEXT",
                nullable: false,
                defaultValue: 0.1126m);

            migrationBuilder.AddColumn<decimal>(
                name: "ZusSicknessRate",
                table: "TaxYearConfigs",
                type: "TEXT",
                nullable: false,
                defaultValue: 0.0245m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmploymentKup",
                table: "TaxYearConfigs");

            migrationBuilder.DropColumn(
                name: "YoungReliefLimit",
                table: "TaxYearConfigs");

            migrationBuilder.DropColumn(
                name: "ZusAnnualCap",
                table: "TaxYearConfigs");

            migrationBuilder.DropColumn(
                name: "ZusPensionDisabilityRate",
                table: "TaxYearConfigs");

            migrationBuilder.DropColumn(
                name: "ZusSicknessRate",
                table: "TaxYearConfigs");
        }
    }
}
