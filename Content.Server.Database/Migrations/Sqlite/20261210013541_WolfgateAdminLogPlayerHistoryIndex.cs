using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgateAdminLogPlayerHistoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_admin_log_player_player_user_id",
                table: "admin_log_player");

            migrationBuilder.CreateIndex(
                name: "IX_admin_log_player_player_user_id_round_id_log_id",
                table: "admin_log_player",
                columns: new[] { "player_user_id", "round_id", "log_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_admin_log_player_player_user_id_round_id_log_id",
                table: "admin_log_player");

            migrationBuilder.CreateIndex(
                name: "IX_admin_log_player_player_user_id",
                table: "admin_log_player",
                column: "player_user_id");
        }
    }
}
