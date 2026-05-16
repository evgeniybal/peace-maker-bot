using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mediator.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameCompleteToReportsReadyAddJointStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE \"Sessions\" SET \"Status\" = 'ReportsReady' WHERE \"Status\" = 'Complete'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE \"Sessions\" SET \"Status\" = 'Complete' WHERE \"Status\" IN ('ReportsReady', 'JointSession', 'Agreed')");
        }
    }
}
