using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class RemoveUnusedTablesAndColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SQLite cannot drop a table only when it is empty, so a table that holds rows
            // stops the migration with a named error instead of losing them.
            foreach ((string table, string columns) in DroppedTables)
            {
                migrationBuilder.Sql($"CREATE TABLE IF NOT EXISTS \"{table}\" ({columns});");
                migrationBuilder.Sql(RefuseWhenFilled(table, $"SELECT COUNT(*) FROM \"{table}\""));
            }

            migrationBuilder.Sql(
                RefuseWhenFilled(
                    "Medias.VideoFileId",
                    "SELECT COUNT(*) FROM \"Medias\" WHERE \"VideoFileId\" IS NOT NULL"
                )
            );

            migrationBuilder.DropForeignKey(
                name: "FK_Medias_VideoFiles_VideoFileId",
                table: "Medias"
            );

            migrationBuilder.DropTable(name: "MediaAttachments");

            migrationBuilder.DropTable(name: "MediaStreams");

            migrationBuilder.DropTable(name: "Messages");

            migrationBuilder.DropTable(name: "NotificationUser");

            migrationBuilder.DropTable(name: "RunningTasks");

            migrationBuilder.DropTable(name: "Notifications");

            migrationBuilder.DropIndex(name: "IX_Medias_VideoFileId_Src", table: "Medias");

            // The EF drop rebuilds VideoFiles after every statement of this migration and
            // takes its orphan-cleanup trigger with the old table; the native drop keeps it.
            migrationBuilder.Sql("ALTER TABLE \"VideoFiles\" DROP COLUMN \"Chapters\";");

            migrationBuilder.DropColumn(name: "VideoFileId", table: "Medias");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Chapters",
                table: "VideoFiles",
                type: "TEXT",
                maxLength: 256,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "VideoFileId",
                table: "Medias",
                type: "TEXT",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "MediaAttachments",
                columns: table => new { Id = table.Column<string>(type: "TEXT", nullable: false) },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediaAttachments", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "MediaStreams",
                columns: table => new { Id = table.Column<string>(type: "TEXT", nullable: false) },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediaStreams", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "Messages",
                columns: table => new { Id = table.Column<string>(type: "TEXT", nullable: false) },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Messages", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new { Id = table.Column<string>(type: "TEXT", nullable: false) },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "RunningTasks",
                columns: table => new { Id = table.Column<string>(type: "TEXT", nullable: false) },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RunningTasks", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "NotificationUser",
                columns: table => new
                {
                    NotificationId = table.Column<string>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationUser", x => new
                    {
                        x.NotificationId,
                        x.UserId,
                    });
                    table.ForeignKey(
                        name: "FK_NotificationUser_Notifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "Notifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_NotificationUser_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_Medias_VideoFileId_Src",
                table: "Medias",
                columns: new[] { "VideoFileId", "Src" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_NotificationUser_UserId",
                table: "NotificationUser",
                column: "UserId"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Medias_VideoFiles_VideoFileId",
                table: "Medias",
                column: "VideoFileId",
                principalTable: "VideoFiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );
        }

        private static readonly (string Table, string Columns)[] DroppedTables =
        [
            ("MediaAttachments", "\"Id\" TEXT NOT NULL PRIMARY KEY"),
            ("MediaStreams", "\"Id\" TEXT NOT NULL PRIMARY KEY"),
            ("Messages", "\"Id\" TEXT NOT NULL PRIMARY KEY"),
            ("Notifications", "\"Id\" TEXT NOT NULL PRIMARY KEY"),
            ("RunningTasks", "\"Id\" TEXT NOT NULL PRIMARY KEY"),
            ("NotificationUser", "\"NotificationId\" TEXT NOT NULL, \"UserId\" TEXT NOT NULL"),
        ];

        private static string RefuseWhenFilled(string subject, string countSql) => $"""
            CREATE TEMP TABLE "RowGuard" ("{subject} still holds rows" INTEGER NOT NULL CHECK ("{subject} still holds rows" = 0));
            INSERT INTO "RowGuard" {countSql};
            DROP TABLE "RowGuard";
            """;
    }
}
