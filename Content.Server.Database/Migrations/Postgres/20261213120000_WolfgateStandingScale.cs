using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <summary>
    /// Moves contract standing onto the hundredfold scale ranks are counted on now, keeping each character's rank:
    /// the new rank floors are 250, 750, 1750 and 3500, where they were 1, 3, 6 and 10. Senior, the old top rank, stays
    /// below Partner's 6000.
    /// </summary>
    public partial class WolfgateStandingScale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE wolfgate_contract_standing SET points = CASE
                    WHEN points <= 0 THEN GREATEST(points * 100, -2000)
                    WHEN points = 1 THEN 250
                    WHEN points <= 3 THEN 250 + (points - 1) * 250
                    WHEN points <= 6 THEN 750 + (points - 3) * 1000 / 3
                    WHEN points <= 10 THEN 1750 + (points - 6) * 875 / 2
                    ELSE LEAST(3500 + (points - 10) * 100, 5999)
                END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE wolfgate_contract_standing SET points = CASE
                    WHEN points <= 0 THEN GREATEST(points / 100, -20)
                    WHEN points < 250 THEN 0
                    WHEN points < 750 THEN 1 + (points - 250) / 250
                    WHEN points < 1750 THEN 3 + (points - 750) * 3 / 1000
                    WHEN points < 3500 THEN 6 + (points - 1750) * 2 / 875
                    ELSE LEAST(10 + (points - 3500) / 100, 40)
                END;");
        }
    }
}
