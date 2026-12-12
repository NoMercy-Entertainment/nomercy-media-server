using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddWatchHistoryTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WatchHistory",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VideoFileId = table.Column<string>(type: "TEXT", nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    MovieId = table.Column<int>(type: "INTEGER", nullable: true),
                    TvId = table.Column<int>(type: "INTEGER", nullable: true),
                    EpisodeId = table.Column<int>(type: "INTEGER", nullable: true),
                    CollectionId = table.Column<int>(type: "INTEGER", nullable: true),
                    SpecialId = table.Column<string>(type: "TEXT", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", rowVersion: true, nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", rowVersion: true, nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WatchHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WatchHistory_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHistory_UserId_CollectionId",
                table: "WatchHistory",
                columns: new[] { "UserId", "CollectionId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHistory_UserId_MovieId",
                table: "WatchHistory",
                columns: new[] { "UserId", "MovieId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHistory_UserId_SpecialId",
                table: "WatchHistory",
                columns: new[] { "UserId", "SpecialId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHistory_UserId_TvId",
                table: "WatchHistory",
                columns: new[] { "UserId", "TvId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHistory_UserId_VideoFileId",
                table: "WatchHistory",
                columns: new[] { "UserId", "VideoFileId" });

            // One history row per finished play (95% episode, 90% movie, WatchedRules), so no
            // user loses a watched mark. The row reuses the UserData id; Down drops the table.
            migrationBuilder.Sql(
                """
                INSERT INTO "WatchHistory"
                    ("Id", "UserId", "VideoFileId", "Type", "MovieId", "TvId", "EpisodeId",
                     "CollectionId", "SpecialId", "FinishedAt")
                SELECT ud."Id", ud."UserId", ud."VideoFileId", ud."Type", ud."MovieId", ud."TvId",
                       vf."EpisodeId", ud."CollectionId", ud."SpecialId",
                       COALESCE(replace(replace(ud."LastPlayedDate", 'T', ' '), 'Z', ''), CURRENT_TIMESTAMP)
                FROM "UserData" ud
                JOIN "VideoFiles" vf ON vf."Id" = ud."VideoFileId"
                WHERE ud."Time" IS NOT NULL
                  AND length(vf."Duration") >= 8
                  AND substr(vf."Duration", 3, 1) = ':'
                  AND substr(vf."Duration", 6, 1) = ':'
                  AND ud."Time" >= (
                        CAST(substr(vf."Duration", 1, 2) AS INTEGER) * 3600
                        + CAST(substr(vf."Duration", 4, 2) AS INTEGER) * 60
                        + CAST(substr(vf."Duration", 7, 2) AS INTEGER)
                      ) * (CASE WHEN ud."Type" IN ('movie', 'collection') THEN 0.90 ELSE 0.95 END)
                  AND (
                        CAST(substr(vf."Duration", 1, 2) AS INTEGER) * 3600
                        + CAST(substr(vf."Duration", 4, 2) AS INTEGER) * 60
                        + CAST(substr(vf."Duration", 7, 2) AS INTEGER)
                      ) > 0;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WatchHistory");
        }
    }
}
