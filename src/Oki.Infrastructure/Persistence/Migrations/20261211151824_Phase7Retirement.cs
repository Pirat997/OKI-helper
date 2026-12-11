using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Oki.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase7Retirement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CalculationRuns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Type = table.Column<string>(type: "TEXT", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    InputJson = table.Column<string>(type: "TEXT", nullable: false),
                    OutputJson = table.Column<string>(type: "TEXT", nullable: false),
                    EngineVersion = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CalculationRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CalculationRuns_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TaxYearConfigs",
                columns: table => new
                {
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    IkeLimit = table.Column<decimal>(type: "TEXT", nullable: false),
                    IkzeLimit = table.Column<decimal>(type: "TEXT", nullable: false),
                    IkzeSelfEmployedLimit = table.Column<decimal>(type: "TEXT", nullable: false),
                    OkiLimit = table.Column<decimal>(type: "TEXT", nullable: false),
                    PitAllowance = table.Column<decimal>(type: "TEXT", nullable: false),
                    PitThreshold = table.Column<decimal>(type: "TEXT", nullable: false),
                    PitLowerRate = table.Column<decimal>(type: "TEXT", nullable: false),
                    PitUpperRate = table.Column<decimal>(type: "TEXT", nullable: false),
                    BelkaRate = table.Column<decimal>(type: "TEXT", nullable: false),
                    IkzeExitRate = table.Column<decimal>(type: "TEXT", nullable: false),
                    OkiTaxRate = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxYearConfigs", x => x.Year);
                });

            migrationBuilder.CreateTable(
                name: "TreasuryBondHoldings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AccountId = table.Column<int>(type: "INTEGER", nullable: false),
                    Series = table.Column<string>(type: "TEXT", nullable: false),
                    PurchaseDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    FirstRatePercent = table.Column<decimal>(type: "TEXT", nullable: false),
                    MarginPercent = table.Column<decimal>(type: "TEXT", nullable: false),
                    IndexRatePercent = table.Column<decimal>(type: "TEXT", nullable: false),
                    FeePerBond = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TreasuryBondHoldings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TreasuryBondHoldings_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "TaxYearConfigs",
                columns: new[] { "Year", "BelkaRate", "IkeLimit", "IkzeExitRate", "IkzeLimit", "IkzeSelfEmployedLimit", "OkiLimit", "OkiTaxRate", "PitAllowance", "PitLowerRate", "PitThreshold", "PitUpperRate" },
                values: new object[,]
                {
                    { 2026, 0.19m, 28260m, 0.10m, 11304m, 16956m, 0m, 0m, 30000m, 0.12m, 120000m, 0.32m },
                    { 2027, 0.19m, 28260m, 0.10m, 11304m, 16956m, 100000m, 0.0085m, 30000m, 0.12m, 120000m, 0.32m }
                });

            migrationBuilder.CreateIndex(
                name: "IX_CalculationRuns_UserId",
                table: "CalculationRuns",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_TreasuryBondHoldings_AccountId",
                table: "TreasuryBondHoldings",
                column: "AccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CalculationRuns");

            migrationBuilder.DropTable(
                name: "TaxYearConfigs");

            migrationBuilder.DropTable(
                name: "TreasuryBondHoldings");
        }
    }
}
