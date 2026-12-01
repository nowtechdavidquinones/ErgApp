using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class WodKindAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "Wods",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "Wods",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // A box had any number of WODs a day; the first planned each day stays the daily one, the rest become extras.
            migrationBuilder.Sql(@"UPDATE ""Wods"" AS w SET ""Kind"" = 1
WHERE EXISTS (SELECT 1 FROM ""Wods"" AS o WHERE o.""BoxId"" = w.""BoxId"" AND o.""Day"" = w.""Day""
  AND (o.""CreatedAt"" < w.""CreatedAt"" OR (o.""CreatedAt"" = w.""CreatedAt"" AND o.""Id"" < w.""Id"")));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "Wods");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Wods");
        }
    }
}
