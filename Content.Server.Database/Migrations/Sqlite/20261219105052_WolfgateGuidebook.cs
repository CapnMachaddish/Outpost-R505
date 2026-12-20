using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgateGuidebook : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_page_stat",
                columns: table => new
                {
                    wolfgate_guidebook_page_stat_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    day = table.Column<DateTime>(type: "TEXT", nullable: false),
                    page = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    views = table.Column<int>(type: "INTEGER", nullable: false),
                    unique_players = table.Column<int>(type: "INTEGER", nullable: false),
                    seconds = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_page_stat", x => x.wolfgate_guidebook_page_stat_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_player",
                columns: table => new
                {
                    wolfgate_guidebook_player_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    data = table.Column<string>(type: "TEXT", nullable: false),
                    saved = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_player", x => x.wolfgate_guidebook_player_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_rating",
                columns: table => new
                {
                    wolfgate_guidebook_rating_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    page = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    page_hash = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    helpful = table.Column<bool>(type: "INTEGER", nullable: false),
                    reason = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    time = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_rating", x => x.wolfgate_guidebook_rating_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_report",
                columns: table => new
                {
                    wolfgate_guidebook_report_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    page = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    heading = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    page_hash = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    created = table.Column<DateTime>(type: "TEXT", nullable: false),
                    handled_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    handled_by_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    handled_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    reply = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    reply_seen = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_report", x => x.wolfgate_guidebook_report_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_revision",
                columns: table => new
                {
                    wolfgate_guidebook_revision_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    page = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    author_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    author_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    base_hash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "TEXT", nullable: false),
                    summary = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    reviewer_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reviewer_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    review_note = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                    created = table.Column<DateTime>(type: "TEXT", nullable: false),
                    reviewed = table.Column<DateTime>(type: "TEXT", nullable: true),
                    live = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_revision", x => x.wolfgate_guidebook_revision_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_search_miss",
                columns: table => new
                {
                    wolfgate_guidebook_search_miss_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    day = table.Column<DateTime>(type: "TEXT", nullable: false),
                    term = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    count = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_search_miss", x => x.wolfgate_guidebook_search_miss_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_visit",
                columns: table => new
                {
                    wolfgate_guidebook_visit_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    page = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    opened = table.Column<DateTime>(type: "TEXT", nullable: false),
                    seconds = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_visit", x => x.wolfgate_guidebook_visit_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_page_stat_day_page",
                table: "wolfgate_guidebook_page_stat",
                columns: new[] { "day", "page" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_player_player_user_id",
                table: "wolfgate_guidebook_player",
                column: "player_user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_rating_page",
                table: "wolfgate_guidebook_rating",
                column: "page");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_rating_player_user_id_page",
                table: "wolfgate_guidebook_rating",
                columns: new[] { "player_user_id", "page" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_report_page",
                table: "wolfgate_guidebook_report",
                column: "page");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_report_player_user_id_created",
                table: "wolfgate_guidebook_report",
                columns: new[] { "player_user_id", "created" });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_report_status_created",
                table: "wolfgate_guidebook_report",
                columns: new[] { "status", "created" });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_revision_author_user_id_created",
                table: "wolfgate_guidebook_revision",
                columns: new[] { "author_user_id", "created" });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_revision_page",
                table: "wolfgate_guidebook_revision",
                column: "page");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_revision_status",
                table: "wolfgate_guidebook_revision",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_search_miss_day_term",
                table: "wolfgate_guidebook_search_miss",
                columns: new[] { "day", "term" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_visit_opened",
                table: "wolfgate_guidebook_visit",
                column: "opened");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_visit_page",
                table: "wolfgate_guidebook_visit",
                column: "page");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_guidebook_visit_player_user_id",
                table: "wolfgate_guidebook_visit",
                column: "player_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_page_stat");

            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_player");

            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_rating");

            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_report");

            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_revision");

            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_search_miss");

            migrationBuilder.DropTable(
                name: "wolfgate_guidebook_visit");
        }
    }
}
