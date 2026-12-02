using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Corrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StrokeRateCap",
                table: "WodSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                table: "Results",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedBy",
                table: "Results",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BrokeRateCap",
                table: "Results",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TransferredAt",
                table: "Results",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TransferredBy",
                table: "Results",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TransferredFrom",
                table: "Results",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StrokeRateCap",
                table: "ContestSegments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HidesRankingsByDefault",
                table: "Boxes",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StrokeRateCap",
                table: "WodSegments");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "ArchivedBy",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "BrokeRateCap",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "TransferredAt",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "TransferredBy",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "TransferredFrom",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "StrokeRateCap",
                table: "ContestSegments");

            migrationBuilder.DropColumn(
                name: "HidesRankingsByDefault",
                table: "Boxes");
        }
    }
}
