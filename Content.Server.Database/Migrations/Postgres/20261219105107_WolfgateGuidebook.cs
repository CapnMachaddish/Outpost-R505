using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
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
                    wolfgate_guidebook_page_stat_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    day = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    page = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    views = table.Column<int>(type: "integer", nullable: false),
                    unique_players = table.Column<int>(type: "integer", nullable: false),
                    seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_page_stat", x => x.wolfgate_guidebook_page_stat_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_player",
                columns: table => new
                {
                    wolfgate_guidebook_player_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<string>(type: "text", nullable: false),
                    saved = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_player", x => x.wolfgate_guidebook_player_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_rating",
                columns: table => new
                {
                    wolfgate_guidebook_rating_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    page_hash = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    helpful = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_rating", x => x.wolfgate_guidebook_rating_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_report",
                columns: table => new
                {
                    wolfgate_guidebook_report_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    heading = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    page_hash = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    handled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    handled_by_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    handled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reply = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    reply_seen = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_report", x => x.wolfgate_guidebook_report_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_revision",
                columns: table => new
                {
                    wolfgate_guidebook_revision_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    page = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    base_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    summary = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reviewer_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewer_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    review_note = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reviewed = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    live = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_revision", x => x.wolfgate_guidebook_revision_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_search_miss",
                columns: table => new
                {
                    wolfgate_guidebook_search_miss_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    day = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    term = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_guidebook_search_miss", x => x.wolfgate_guidebook_search_miss_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_guidebook_visit",
                columns: table => new
                {
                    wolfgate_guidebook_visit_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    opened = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    seconds = table.Column<int>(type: "integer", nullable: false)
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
