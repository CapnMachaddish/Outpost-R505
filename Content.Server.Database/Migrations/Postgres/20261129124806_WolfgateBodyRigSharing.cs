using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateBodyRigSharing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "part",
                table: "wolfgate_body_rig_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "published_at",
                table: "wolfgate_body_rig_entry",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "revision",
                table: "wolfgate_body_rig",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_body_rig_entry_part_published_at",
                table: "wolfgate_body_rig_entry",
                columns: new[] { "part", "published_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_wolfgate_body_rig_entry_part_published_at",
                table: "wolfgate_body_rig_entry");

            migrationBuilder.DropColumn(
                name: "part",
                table: "wolfgate_body_rig_entry");

            migrationBuilder.DropColumn(
                name: "published_at",
                table: "wolfgate_body_rig_entry");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "wolfgate_body_rig");
        }
    }
}
