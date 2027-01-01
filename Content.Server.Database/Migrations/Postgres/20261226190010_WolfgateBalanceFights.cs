using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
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
                    wolfgate_balance_fight_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    day = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    weapon = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ammo = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_outer = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    target_hardsuit = table.Column<bool>(type: "boolean", nullable: false),
                    attacker_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attacker_species = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    friendly = table.Column<bool>(type: "boolean", nullable: false),
                    hits = table.Column<int>(type: "integer", nullable: false),
                    damage = table.Column<double>(type: "double precision", nullable: false),
                    downs = table.Column<int>(type: "integer", nullable: false),
                    kills = table.Column<int>(type: "integer", nullable: false)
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
