using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pastel.Modules.Huella.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHuellaTextPair : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PairId",
                schema: "huella",
                table: "cover_letters",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PairPendingJson",
                schema: "huella",
                table: "cover_letters",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PairId",
                schema: "huella",
                table: "application_emails",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PairPendingJson",
                schema: "huella",
                table: "application_emails",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_cover_letters_PairId",
                schema: "huella",
                table: "cover_letters",
                column: "PairId");

            migrationBuilder.CreateIndex(
                name: "IX_application_emails_PairId",
                schema: "huella",
                table: "application_emails",
                column: "PairId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_cover_letters_PairId",
                schema: "huella",
                table: "cover_letters");

            migrationBuilder.DropIndex(
                name: "IX_application_emails_PairId",
                schema: "huella",
                table: "application_emails");

            migrationBuilder.DropColumn(
                name: "PairId",
                schema: "huella",
                table: "cover_letters");

            migrationBuilder.DropColumn(
                name: "PairPendingJson",
                schema: "huella",
                table: "cover_letters");

            migrationBuilder.DropColumn(
                name: "PairId",
                schema: "huella",
                table: "application_emails");

            migrationBuilder.DropColumn(
                name: "PairPendingJson",
                schema: "huella",
                table: "application_emails");
        }
    }
}
