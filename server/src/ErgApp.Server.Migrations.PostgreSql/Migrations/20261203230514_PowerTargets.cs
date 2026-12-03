using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class PowerTargets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PowerKind",
                table: "WodSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PowerMarginPercent",
                table: "WodSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PowerValue",
                table: "WodSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PowerKind",
                table: "ContestSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PowerMarginPercent",
                table: "ContestSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PowerValue",
                table: "ContestSegments",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PowerKind",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "PowerMarginPercent",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "PowerValue",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "PowerKind",
                table: "ContestSegments");

            migrationBuilder.DropColumn(
                name: "PowerMarginPercent",
                table: "ContestSegments");

            migrationBuilder.DropColumn(
                name: "PowerValue",
                table: "ContestSegments");
        }
    }
}
