using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateSideServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "server_id",
                table: "wolfgate_bank_ledger",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "wolfgate_account_lease",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<int>(type: "integer", nullable: false),
                    instance = table.Column<Guid>(type: "uuid", nullable: false),
                    since = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    wanted = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_account_lease", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_side_mail",
                columns: table => new
                {
                    wolfgate_side_mail_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    server_id = table.Column<int>(type: "integer", nullable: false),
                    from_side = table.Column<bool>(type: "boolean", nullable: false),
                    amount = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_side_mail", x => x.wolfgate_side_mail_id);
                    table.ForeignKey(
                        name: "FK_wolfgate_side_mail_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_side_server",
                columns: table => new
                {
                    server_id = table.Column<int>(type: "integer", nullable: false),
                    role = table.Column<int>(type: "integer", nullable: false),
                    instance = table.Column<Guid>(type: "uuid", nullable: false),
                    alive_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_side_server", x => x.server_id);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_side_total",
                columns: table => new
                {
                    server_id = table.Column<int>(type: "integer", nullable: false),
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    total = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_side_total", x => new { x.server_id, x.profile_id });
                    table.ForeignKey(
                        name: "FK_wolfgate_side_total_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_side_wallet",
                columns: table => new
                {
                    server_id = table.Column<int>(type: "integer", nullable: false),
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    balance = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_side_wallet", x => new { x.server_id, x.profile_id });
                    table.ForeignKey(
                        name: "FK_wolfgate_side_wallet_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_side_mail_profile_id",
                table: "wolfgate_side_mail",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_side_total_profile_id",
                table: "wolfgate_side_total",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_side_wallet_profile_id",
                table: "wolfgate_side_wallet",
                column: "profile_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_account_lease");

            migrationBuilder.DropTable(
                name: "wolfgate_side_mail");

            migrationBuilder.DropTable(
                name: "wolfgate_side_server");

            migrationBuilder.DropTable(
                name: "wolfgate_side_total");

            migrationBuilder.DropTable(
                name: "wolfgate_side_wallet");

            migrationBuilder.DropColumn(
                name: "server_id",
                table: "wolfgate_bank_ledger");
        }
    }
}
