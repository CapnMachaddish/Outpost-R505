using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgateDials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_dial",
                columns: table => new
                {
                    wolfgate_dial_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    server_id = table.Column<int>(type: "INTEGER", nullable: false),
                    dial = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    value = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    changed_by = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    changed_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_dial", x => x.wolfgate_dial_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_dial_change",
                columns: table => new
                {
                    wolfgate_dial_change_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    server_id = table.Column<int>(type: "INTEGER", nullable: false),
                    dial = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    old_value = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    new_value = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    changed_by = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    changed_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    note = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_dial_change", x => x.wolfgate_dial_change_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_dial_server_id_dial",
                table: "wolfgate_dial",
                columns: new[] { "server_id", "dial" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_dial_change_server_id_dial",
                table: "wolfgate_dial_change",
                columns: new[] { "server_id", "dial" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_dial");

            migrationBuilder.DropTable(
                name: "wolfgate_dial_change");
        }
    }
}
