using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AdvancedRankings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HidesRankingUntilClosed",
                table: "Wods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsHidden",
                table: "Results",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsScaled",
                table: "Results",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HidesRankingUntilEnd",
                table: "Challenges",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HidesRankingUntilClosed",
                table: "Wods");

            migrationBuilder.DropColumn(
                name: "IsHidden",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "IsScaled",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "HidesRankingUntilEnd",
                table: "Challenges");
        }
    }
}
