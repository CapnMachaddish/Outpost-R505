using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgateBalanceFights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_balance_fight",
                columns: table => new
                {
                    wolfgate_balance_fight_id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    round_id = table.Column<int>(type: "INTEGER", nullable: false),
                    day = table.Column<DateTime>(type: "TEXT", nullable: false),
                    weapon = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    ammo = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    target_kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    target_outer = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    target_hardsuit = table.Column<bool>(type: "INTEGER", nullable: false),
                    attacker_kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    attacker_species = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    friendly = table.Column<bool>(type: "INTEGER", nullable: false),
                    hits = table.Column<int>(type: "INTEGER", nullable: false),
                    damage = table.Column<double>(type: "REAL", nullable: false),
                    downs = table.Column<int>(type: "INTEGER", nullable: false),
                    kills = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_balance_fight", x => x.wolfgate_balance_fight_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_balance_fight_day",
                table: "wolfgate_balance_fight",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_balance_fight_round_id",
                table: "wolfgate_balance_fight",
                column: "round_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_balance_fight");
        }
    }
}
