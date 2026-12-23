using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgateCompanyRankParent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Added with its foreign key in one statement: AddForeignKey would rebuild the table on SQLite.
            migrationBuilder.Sql(
                """
                ALTER TABLE wolfgate_company_rank ADD COLUMN parent_rank_id INTEGER NULL
                    CONSTRAINT FK_wolfgate_company_rank_wolfgate_company_rank_parent_rank_id
                    REFERENCES wolfgate_company_rank (wolfgate_company_rank_id) ON DELETE SET NULL
                """);

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_company_rank_parent_rank_id",
                table: "wolfgate_company_rank",
                column: "parent_rank_id");

            // Each company's ranks become one line in their old order, so everyone manages whom they did before.
            migrationBuilder.Sql(
                """
                UPDATE wolfgate_company_rank SET parent_rank_id = (
                    SELECT above.wolfgate_company_rank_id FROM wolfgate_company_rank AS above
                    WHERE above.company_id = wolfgate_company_rank.company_id
                      AND (above."order" < wolfgate_company_rank."order"
                        OR (above."order" = wolfgate_company_rank."order"
                          AND above.wolfgate_company_rank_id < wolfgate_company_rank.wolfgate_company_rank_id))
                    ORDER BY above."order" DESC, above.wolfgate_company_rank_id DESC
                    LIMIT 1)
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_wolfgate_company_rank_wolfgate_company_rank_parent_rank_id",
                table: "wolfgate_company_rank");

            migrationBuilder.DropIndex(
                name: "IX_wolfgate_company_rank_parent_rank_id",
                table: "wolfgate_company_rank");

            migrationBuilder.DropColumn(
                name: "parent_rank_id",
                table: "wolfgate_company_rank");
        }
    }
}
