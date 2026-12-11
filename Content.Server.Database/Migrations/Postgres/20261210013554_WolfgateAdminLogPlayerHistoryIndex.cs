using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateAdminLogPlayerHistoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // admin_log_player is a very large table on a live server, and a plain CREATE INDEX holds its
            // writes for as long as the build takes, with the game waiting on its own logs at boot. So build it first,
            // by hand, without that lock:
            //   CREATE INDEX CONCURRENTLY "IX_admin_log_player_player_user_id_round_id_log_id"
            //       ON admin_log_player (player_user_id, round_id, log_id);
            // and this migration finds it there. The new index goes in before the old one goes, so the player
            // foreign key is never without one.
            migrationBuilder.Sql(
                """
                CREATE INDEX IF NOT EXISTS "IX_admin_log_player_player_user_id_round_id_log_id"
                    ON admin_log_player (player_user_id, round_id, log_id);
                DROP INDEX IF EXISTS "IX_admin_log_player_player_user_id";
                """);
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
