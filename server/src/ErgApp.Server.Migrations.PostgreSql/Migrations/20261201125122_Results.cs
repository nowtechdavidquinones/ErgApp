using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErgApp.Server.Migrations.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class Results : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Results",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    BoxId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Origin = table.Column<int>(type: "integer", nullable: false),
                    Scoring = table.Column<int>(type: "integer", nullable: false),
                    TransitionsIncluded = table.Column<bool>(type: "boolean", nullable: false),
                    PlannedSegments = table.Column<int>(type: "integer", nullable: false),
                    IsInterrupted = table.Column<bool>(type: "boolean", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsFinished = table.Column<bool>(type: "boolean", nullable: false),
                    TotalTime = table.Column<long>(type: "bigint", nullable: false),
                    ActiveTime = table.Column<long>(type: "bigint", nullable: false),
                    TotalMeters = table.Column<int>(type: "integer", nullable: false),
                    TotalCalories = table.Column<int>(type: "integer", nullable: false),
                    CompletedSegments = table.Column<int>(type: "integer", nullable: false),
                    PartialWork = table.Column<int>(type: "integer", nullable: false),
                    Review = table.Column<int>(type: "integer", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewNote = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    HasPhoto = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Results", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Results_Boxes_BoxId",
                        column: x => x.BoxId,
                        principalTable: "Boxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Results_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ResultPhotos",
                columns: table => new
                {
                    ResultId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", maxLength: 2097152, nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResultPhotos", x => x.ResultId);
                    table.ForeignKey(
                        name: "FK_ResultPhotos_Results_ResultId",
                        column: x => x.ResultId,
                        principalTable: "Results",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ResultSegments",
                columns: table => new
                {
                    ResultId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Machine = table.Column<int>(type: "integer", nullable: true),
                    Activity = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    TargetKind = table.Column<int>(type: "integer", nullable: false),
                    TargetValue = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Elapsed = table.Column<long>(type: "bigint", nullable: false),
                    Meters = table.Column<int>(type: "integer", nullable: false),
                    Calories = table.Column<int>(type: "integer", nullable: false),
                    AverageStrokeRate = table.Column<int>(type: "integer", nullable: false),
                    AverageWatts = table.Column<int>(type: "integer", nullable: false),
                    AverageHeartRate = table.Column<int>(type: "integer", nullable: true),
                    StrokeCount = table.Column<int>(type: "integer", nullable: true),
                    DragFactor = table.Column<int>(type: "integer", nullable: true),
                    MaximumWatts = table.Column<int>(type: "integer", nullable: true),
                    MaximumHeartRate = table.Column<int>(type: "integer", nullable: true),
                    IsPartial = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResultSegments", x => new { x.ResultId, x.Position });
                    table.ForeignKey(
                        name: "FK_ResultSegments_Results_ResultId",
                        column: x => x.ResultId,
                        principalTable: "Results",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Results_BoxId_StartedAt",
                table: "Results",
                columns: new[] { "BoxId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Results_UserId_StartedAt",
                table: "Results",
                columns: new[] { "UserId", "StartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResultPhotos");

            migrationBuilder.DropTable(
                name: "ResultSegments");

            migrationBuilder.DropTable(
                name: "Results");
        }
    }
}
