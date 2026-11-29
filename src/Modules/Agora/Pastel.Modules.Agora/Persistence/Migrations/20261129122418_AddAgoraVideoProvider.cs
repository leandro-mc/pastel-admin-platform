using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pastel.Modules.Agora.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAgoraVideoProvider : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Se renombra (no se borra) para conservar los videos guardados, que eran todos de YouTube.
            migrationBuilder.RenameColumn(name: "YouTubeId", schema: "agora", table: "video_embeds", newName: "VideoId");

            migrationBuilder.AlterColumn<string>(
                name: "VideoId",
                schema: "agora",
                table: "video_embeds",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(11)",
                oldMaxLength: 11);

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                schema: "agora",
                table: "video_embeds",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "YouTube");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El esquema anterior solo admite YouTube: los videos de otros proveedores no caben en él.
            migrationBuilder.Sql("DELETE FROM agora.video_embeds WHERE \"Provider\" <> 'YouTube';");
            migrationBuilder.DropColumn(name: "Provider", schema: "agora", table: "video_embeds");

            migrationBuilder.AlterColumn<string>(
                name: "VideoId",
                schema: "agora",
                table: "video_embeds",
                type: "character varying(11)",
                maxLength: 11,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);

            migrationBuilder.RenameColumn(name: "VideoId", schema: "agora", table: "video_embeds", newName: "YouTubeId");
        }
    }
}
