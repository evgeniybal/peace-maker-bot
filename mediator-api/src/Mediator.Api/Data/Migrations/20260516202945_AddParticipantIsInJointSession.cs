using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mediator.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddParticipantIsInJointSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsInJointSession",
                table: "Participants",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsInJointSession",
                table: "Participants");
        }
    }
}
