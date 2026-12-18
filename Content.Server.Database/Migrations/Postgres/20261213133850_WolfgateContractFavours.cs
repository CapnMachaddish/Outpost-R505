using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateContractFavours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "favours",
                table: "wolfgate_contract_standing",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "peak",
                table: "wolfgate_contract_standing",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // A rank already held earns no favour now; only ranks reached from here on do.
            migrationBuilder.Sql("UPDATE wolfgate_contract_standing SET peak = points WHERE points > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "favours",
                table: "wolfgate_contract_standing");

            migrationBuilder.DropColumn(
                name: "peak",
                table: "wolfgate_contract_standing");
        }
    }
}
