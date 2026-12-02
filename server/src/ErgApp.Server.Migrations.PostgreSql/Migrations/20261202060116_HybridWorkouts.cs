using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class HybridWorkouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "LoadKilograms",
                table: "WodSegments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Movement",
                table: "WodSegments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LoadKilograms",
                table: "ResultSegments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Movement",
                table: "ResultSegments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Repetitions",
                table: "ResultSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LoadKilograms",
                table: "ContestSegments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Movement",
                table: "ContestSegments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LoadKilograms",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "Movement",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "LoadKilograms",
                table: "ResultSegments");

            migrationBuilder.DropColumn(
                name: "Movement",
                table: "ResultSegments");

            migrationBuilder.DropColumn(
                name: "Repetitions",
                table: "ResultSegments");

            migrationBuilder.DropColumn(
                name: "LoadKilograms",
                table: "ContestSegments");

            migrationBuilder.DropColumn(
                name: "Movement",
                table: "ContestSegments");
        }
    }
}
