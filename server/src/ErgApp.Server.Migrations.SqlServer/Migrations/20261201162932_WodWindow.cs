using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class WodWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosesAt",
                table: "Wods",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OpensAt",
                table: "Wods",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // WODs planned before windows existed stay open their whole day (in UTC: the box's clock is not known here).
            migrationBuilder.Sql("UPDATE [Wods] SET [OpensAt] = CAST([Day] AS datetimeoffset), [ClosesAt] = DATEADD(day, 1, CAST([Day] AS datetimeoffset));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClosesAt",
                table: "Wods");

            migrationBuilder.DropColumn(
                name: "OpensAt",
                table: "Wods");
        }
    }
}
