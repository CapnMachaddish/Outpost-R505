using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgateContractStories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_contract_story",
                columns: table => new
                {
                    wolfgate_contract_story_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    character_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    story = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    chapters = table.Column<int>(type: "INTEGER", nullable: false),
                    updated = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_contract_story", x => x.wolfgate_contract_story_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_contract_story_player_user_id_character_name_story",
                table: "wolfgate_contract_story",
                columns: new[] { "player_user_id", "character_name", "story" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_contract_story");
        }
    }
}
