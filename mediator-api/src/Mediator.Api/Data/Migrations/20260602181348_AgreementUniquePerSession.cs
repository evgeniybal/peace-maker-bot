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

            // Existing data may already contain >1 agreement per session (from a
            // pre-fix race). Keep the most recent per session and drop the rest,
            // otherwise the unique index can't be created.
            migrationBuilder.Sql(@"
                DELETE FROM ""Agreements"" a
                USING ""Agreements"" b
                WHERE a.""SessionId"" = b.""SessionId""
                  AND (a.""CreatedAt"" < b.""CreatedAt""
                       OR (a.""CreatedAt"" = b.""CreatedAt"" AND a.""Id"" < b.""Id""));");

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
