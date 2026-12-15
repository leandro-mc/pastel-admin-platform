using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pastel.Modules.Identity.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSecurityIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_ExpiresAt_active",
                schema: "identity",
                table: "refresh_tokens",
                column: "ExpiresAt",
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_audit_logs_Action_CreatedAt",
                schema: "identity",
                table: "audit_logs",
                columns: new[] { "Action", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_agent_activity_At",
                schema: "identity",
                table: "agent_activity",
                column: "At");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refresh_tokens_ExpiresAt_active",
                schema: "identity",
                table: "refresh_tokens");

            migrationBuilder.DropIndex(
                name: "IX_audit_logs_Action_CreatedAt",
                schema: "identity",
                table: "audit_logs");

            migrationBuilder.DropIndex(
                name: "IX_agent_activity_At",
                schema: "identity",
                table: "agent_activity");
        }
    }
}
