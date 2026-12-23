using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgatePowderGallery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_powder_creation",
                columns: table => new
                {
                    wolfgate_powder_creation_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    author_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    author_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    description = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    hash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    particles = table.Column<int>(type: "INTEGER", nullable: false),
                    save = table.Column<byte[]>(type: "BLOB", nullable: false),
                    thumbnail = table.Column<byte[]>(type: "BLOB", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    removed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_powder_creation", x => x.wolfgate_powder_creation_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_powder_like",
                columns: table => new
                {
                    creation_id = table.Column<int>(type: "INTEGER", nullable: false),
                    user_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_powder_like", x => new { x.creation_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_wolfgate_powder_like_wolfgate_powder_creation_creation_id",
                        column: x => x.creation_id,
                        principalTable: "wolfgate_powder_creation",
                        principalColumn: "wolfgate_powder_creation_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_powder_creation_hash",
                table: "wolfgate_powder_creation",
                column: "hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_powder_like_user_id",
                table: "wolfgate_powder_like",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_powder_like");

            migrationBuilder.DropTable(
                name: "wolfgate_powder_creation");
        }
    }
}
