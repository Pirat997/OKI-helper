using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Oki.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase5Gem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GemConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    EquityUsInstrumentId = table.Column<int>(type: "INTEGER", nullable: false),
                    EquityExUsInstrumentId = table.Column<int>(type: "INTEGER", nullable: false),
                    BondsInstrumentId = table.Column<int>(type: "INTEGER", nullable: false),
                    LookbackMonths = table.Column<int>(type: "INTEGER", nullable: false),
                    SkipMostRecentMonth = table.Column<bool>(type: "INTEGER", nullable: false),
                    RebalanceDay = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GemConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GemConfigs_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GemSignals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    EquityUsReturn = table.Column<decimal>(type: "TEXT", nullable: false),
                    EquityExUsReturn = table.Column<decimal>(type: "TEXT", nullable: false),
                    BondsReturn = table.Column<decimal>(type: "TEXT", nullable: false),
                    Signal = table.Column<string>(type: "TEXT", nullable: false),
                    EngineVersion = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GemSignals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GemSignals_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GemConfigs_UserId",
                table: "GemConfigs",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GemSignals_UserId_Date",
                table: "GemSignals",
                columns: new[] { "UserId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GemConfigs");

            migrationBuilder.DropTable(
                name: "GemSignals");
        }
    }
}
