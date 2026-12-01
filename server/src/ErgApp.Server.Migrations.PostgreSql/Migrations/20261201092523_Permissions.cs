using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Permissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Role",
                table: "Memberships",
                newName: "Permissions");

            // The old roles become the two permissions: athlete 0 -> none, coach 1 -> coach (2), admin 2 -> manage and coach (3).
            migrationBuilder.Sql(@"UPDATE ""Memberships"" SET ""Permissions"" = CASE ""Permissions"" WHEN 2 THEN 3 WHEN 1 THEN 2 ELSE 0 END;");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SuspendedAt",
                table: "Memberships",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SuspendedAt",
                table: "Boxes",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to roles: whoever manages is admin (2), only coaching is coach (1), nothing is athlete (0).
            migrationBuilder.Sql(@"UPDATE ""Memberships"" SET ""Permissions"" = CASE ""Permissions"" WHEN 3 THEN 2 WHEN 1 THEN 2 WHEN 2 THEN 1 ELSE 0 END;");

            migrationBuilder.DropColumn(
                name: "SuspendedAt",
                table: "Memberships");

            migrationBuilder.DropColumn(
                name: "SuspendedAt",
                table: "Boxes");

            migrationBuilder.RenameColumn(
                name: "Permissions",
                table: "Memberships",
                newName: "Role");
        }
    }
}
