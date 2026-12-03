using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AthleteNickname : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Nickname",
                table: "AthleteProfiles",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Nickname",
                table: "AthleteProfiles");
        }
    }
}
