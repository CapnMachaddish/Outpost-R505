using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateCrossing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "address",
                table: "wolfgate_side_server",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cap",
                table: "wolfgate_side_server",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "players",
                table: "wolfgate_side_server",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "wolfgate_crossing",
                columns: table => new
                {
                    wolfgate_crossing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    from_server_id = table.Column<int>(type: "integer", nullable: false),
                    to_role = table.Column<int>(type: "integer", nullable: false),
                    planet = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    body = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    left_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    arrived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    arrived_server_id = table.Column<int>(type: "integer", nullable: true),
                    arrived_instance = table.Column<Guid>(type: "uuid", nullable: true),
                    settled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_crossing", x => x.wolfgate_crossing_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_crossing_user_id",
                table: "wolfgate_crossing",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_crossing");

            migrationBuilder.DropColumn(
                name: "address",
                table: "wolfgate_side_server");

            migrationBuilder.DropColumn(
                name: "cap",
                table: "wolfgate_side_server");

            migrationBuilder.DropColumn(
                name: "players",
                table: "wolfgate_side_server");
        }
    }
}
