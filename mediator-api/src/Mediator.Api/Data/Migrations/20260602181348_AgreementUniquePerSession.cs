using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mediator.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AgreementUniquePerSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Agreements_SessionId",
                table: "Agreements");

            migrationBuilder.CreateIndex(
                name: "IX_Agreements_SessionId",
                table: "Agreements",
                column: "SessionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Agreements_SessionId",
                table: "Agreements");

            migrationBuilder.CreateIndex(
                name: "IX_Agreements_SessionId",
                table: "Agreements",
                column: "SessionId");
        }
    }
}
