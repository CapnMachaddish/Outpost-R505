using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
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
                    wolfgate_powder_creation_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    particles = table.Column<int>(type: "integer", nullable: false),
                    save = table.Column<byte[]>(type: "bytea", nullable: false),
                    thumbnail = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    removed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_powder_creation", x => x.wolfgate_powder_creation_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_powder_like",
                columns: table => new
                {
                    creation_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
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
