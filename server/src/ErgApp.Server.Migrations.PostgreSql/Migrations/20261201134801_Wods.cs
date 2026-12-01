using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Wods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "WodId",
                table: "Results",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Wods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BoxId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Title = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Scoring = table.Column<int>(type: "integer", nullable: false),
                    TransitionsIncluded = table.Column<bool>(type: "boolean", nullable: false),
                    TimeCap = table.Column<long>(type: "bigint", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wods", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Wods_Boxes_BoxId",
                        column: x => x.BoxId,
                        principalTable: "Boxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WodSegments",
                columns: table => new
                {
                    WodId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Machine = table.Column<int>(type: "integer", nullable: true),
                    Activity = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    TargetKind = table.Column<int>(type: "integer", nullable: false),
                    TargetValue = table.Column<int>(type: "integer", nullable: false),
                    RestAfter = table.Column<long>(type: "bigint", nullable: true),
                    TargetStrokeRate = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WodSegments", x => new { x.WodId, x.Position });
                    table.ForeignKey(
                        name: "FK_WodSegments_Wods_WodId",
                        column: x => x.WodId,
                        principalTable: "Wods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Results_WodId",
                table: "Results",
                column: "WodId");

            migrationBuilder.CreateIndex(
                name: "IX_Wods_BoxId_Day",
                table: "Wods",
                columns: new[] { "BoxId", "Day" });

            migrationBuilder.AddForeignKey(
                name: "FK_Results_Wods_WodId",
                table: "Results",
                column: "WodId",
                principalTable: "Wods",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Results_Wods_WodId",
                table: "Results");

            migrationBuilder.DropTable(
                name: "WodSegments");

            migrationBuilder.DropTable(
                name: "Wods");

            migrationBuilder.DropIndex(
                name: "IX_Results_WodId",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "WodId",
                table: "Results");
        }
    }
}
