using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddWatchListItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WatchListItems",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MovieId = table.Column<int>(type: "INTEGER", nullable: true),
                    TvId = table.Column<int>(type: "INTEGER", nullable: true),
                    CollectionId = table.Column<int>(type: "INTEGER", nullable: true),
                    SpecialId = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(
                        type: "TEXT",
                        rowVersion: true,
                        nullable: false,
                        defaultValueSql: "CURRENT_TIMESTAMP"
                    ),
                    UpdatedAt = table.Column<DateTime>(
                        type: "TEXT",
                        rowVersion: true,
                        nullable: false,
                        defaultValueSql: "CURRENT_TIMESTAMP"
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WatchListItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WatchListItems_Collections_CollectionId",
                        column: x => x.CollectionId,
                        principalTable: "Collections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_WatchListItems_Movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "Movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_WatchListItems_Specials_SpecialId",
                        column: x => x.SpecialId,
                        principalTable: "Specials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_WatchListItems_Tvs_TvId",
                        column: x => x.TvId,
                        principalTable: "Tvs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_WatchListItems_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_CollectionId",
                table: "WatchListItems",
                column: "CollectionId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_MovieId",
                table: "WatchListItems",
                column: "MovieId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_SpecialId",
                table: "WatchListItems",
                column: "SpecialId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_TvId",
                table: "WatchListItems",
                column: "TvId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_UserId_CollectionId",
                table: "WatchListItems",
                columns: new[] { "UserId", "CollectionId" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_UserId_MovieId",
                table: "WatchListItems",
                columns: new[] { "UserId", "MovieId" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_UserId_SpecialId",
                table: "WatchListItems",
                columns: new[] { "UserId", "SpecialId" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_WatchListItems_UserId_TvId",
                table: "WatchListItems",
                columns: new[] { "UserId", "TvId" },
                unique: true
            );

            // A Time 0 row meant "on my watch list". Each kind copies the first such row
            // of a (user, title) that has no real progress; the row id doubles as the new
            // id, so a later kind skips ids already taken.
            foreach (string column in new[] { "MovieId", "TvId", "CollectionId", "SpecialId" })
            {
                migrationBuilder.Sql(
                    $@"INSERT INTO WatchListItems (Id, UserId, {column})
SELECT MIN(ud.Id), ud.UserId, ud.{column}
FROM UserData ud
WHERE ud.{column} IS NOT NULL
  AND COALESCE(ud.Time, 0) <= 0
  AND ud.RemovedFromContinueWatching = 0
  AND ud.Id NOT IN (SELECT Id FROM WatchListItems)
  AND NOT EXISTS (
    SELECT 1 FROM UserData o
    WHERE o.UserId = ud.UserId AND o.{column} = ud.{column} AND o.Time > 0)
GROUP BY ud.UserId, ud.{column}"
                );
            }

            migrationBuilder.Sql(
                @"DELETE FROM UserData
WHERE COALESCE(Time, 0) <= 0
  AND (Audio IS NULL OR Audio = '')
  AND (Subtitle IS NULL OR Subtitle = '')"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Put the Time 0 row back on the file the old watch-list add chose.
            migrationBuilder.Sql(
                @"INSERT OR IGNORE INTO UserData (Id, UserId, MovieId, VideoFileId, Type, Time, LastPlayedDate, RemovedFromContinueWatching)
SELECT w.Id, w.UserId, w.MovieId,
  (SELECT vf.Id FROM VideoFiles vf WHERE vf.MovieId = w.MovieId AND vf.Folder IS NOT NULL ORDER BY vf.Id LIMIT 1),
  'movie', 0, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), 0
FROM WatchListItems w
WHERE w.MovieId IS NOT NULL
  AND EXISTS (SELECT 1 FROM VideoFiles vf WHERE vf.MovieId = w.MovieId AND vf.Folder IS NOT NULL)
  AND NOT EXISTS (
    SELECT 1 FROM UserData o WHERE o.UserId = w.UserId AND o.MovieId = w.MovieId)"
            );

            migrationBuilder.Sql(
                @"INSERT OR IGNORE INTO UserData (Id, UserId, TvId, VideoFileId, Type, Time, LastPlayedDate, RemovedFromContinueWatching)
SELECT w.Id, w.UserId, w.TvId,
  (SELECT vf.Id FROM VideoFiles vf JOIN Episodes e ON e.Id = vf.EpisodeId
    WHERE e.TvId = w.TvId AND e.SeasonNumber = 1 AND e.EpisodeNumber = 1 ORDER BY vf.Id LIMIT 1),
  'tv', 0, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), 0
FROM WatchListItems w
WHERE w.TvId IS NOT NULL
  AND EXISTS (SELECT 1 FROM VideoFiles vf JOIN Episodes e ON e.Id = vf.EpisodeId
    WHERE e.TvId = w.TvId AND e.SeasonNumber = 1 AND e.EpisodeNumber = 1)
  AND NOT EXISTS (
    SELECT 1 FROM UserData o WHERE o.UserId = w.UserId AND o.TvId = w.TvId)"
            );

            migrationBuilder.Sql(
                @"INSERT OR IGNORE INTO UserData (Id, UserId, CollectionId, VideoFileId, Type, Time, LastPlayedDate, RemovedFromContinueWatching)
SELECT w.Id, w.UserId, w.CollectionId,
  (SELECT vf.Id FROM CollectionMovie cm JOIN Movies m ON m.Id = cm.MovieId JOIN VideoFiles vf ON vf.MovieId = m.Id
    WHERE cm.CollectionId = w.CollectionId AND vf.Folder IS NOT NULL
    ORDER BY m.TitleSort, m.Id, vf.Id LIMIT 1),
  'collection', 0, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), 0
FROM WatchListItems w
WHERE w.CollectionId IS NOT NULL
  AND EXISTS (SELECT 1 FROM CollectionMovie cm JOIN VideoFiles vf ON vf.MovieId = cm.MovieId
    WHERE cm.CollectionId = w.CollectionId AND vf.Folder IS NOT NULL)
  AND NOT EXISTS (
    SELECT 1 FROM UserData o WHERE o.UserId = w.UserId AND o.CollectionId = w.CollectionId)"
            );

            migrationBuilder.Sql(
                @"INSERT OR IGNORE INTO UserData (Id, UserId, SpecialId, VideoFileId, Type, Time, LastPlayedDate, RemovedFromContinueWatching)
SELECT w.Id, w.UserId, w.SpecialId,
  (SELECT vf.Id FROM SpecialItems si
    JOIN VideoFiles vf ON vf.MovieId = si.MovieId OR vf.EpisodeId = si.EpisodeId
    WHERE si.SpecialId = w.SpecialId AND vf.Folder IS NOT NULL
    ORDER BY si.""Order"", vf.Id LIMIT 1),
  'specials', 0, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), 0
FROM WatchListItems w
WHERE w.SpecialId IS NOT NULL
  AND EXISTS (SELECT 1 FROM SpecialItems si
    JOIN VideoFiles vf ON vf.MovieId = si.MovieId OR vf.EpisodeId = si.EpisodeId
    WHERE si.SpecialId = w.SpecialId AND vf.Folder IS NOT NULL)
  AND NOT EXISTS (
    SELECT 1 FROM UserData o WHERE o.UserId = w.UserId AND o.SpecialId = w.SpecialId)"
            );

            migrationBuilder.DropTable(name: "WatchListItems");
        }
    }
}
