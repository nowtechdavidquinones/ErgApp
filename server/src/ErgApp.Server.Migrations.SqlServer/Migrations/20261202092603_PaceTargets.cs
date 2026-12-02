using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class PaceTargets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PaceKind",
                table: "WodSegments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaceMarginMs",
                table: "WodSegments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaceMs",
                table: "WodSegments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaceKind",
                table: "ContestSegments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaceMarginMs",
                table: "ContestSegments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaceMs",
                table: "ContestSegments",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaceKind",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "PaceMarginMs",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "PaceMs",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "PaceKind",
                table: "ContestSegments");

            migrationBuilder.DropColumn(
                name: "PaceMarginMs",
                table: "ContestSegments");

            migrationBuilder.DropColumn(
                name: "PaceMs",
                table: "ContestSegments");
        }
    }
}
