using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddVideoFileFolderAndStreams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EF adds a foreign key by rebuilding VideoFiles, which loses its
            // orphan-cleanup trigger; the native column with its key inline keeps it.
            migrationBuilder.Sql(
                """
                ALTER TABLE "VideoFiles" ADD "FolderId" TEXT NULL
                    CONSTRAINT "FK_VideoFiles_Folders_FolderId" REFERENCES "Folders" ("Id") ON DELETE SET NULL;
                """
            );

            migrationBuilder.CreateTable(
                name: "VideoFileStreams",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    VideoFileId = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    MetadataPosition = table.Column<int>(type: "INTEGER", nullable: true),
                    VideoFilePosition = table.Column<int>(type: "INTEGER", nullable: true),
                    Number = table.Column<int>(type: "INTEGER", nullable: true),
                    Language = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    Label = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    Type = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    Ext = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    Codec = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    FileHash = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    FileSize = table.Column<long>(type: "INTEGER", nullable: true),
                    Width = table.Column<int>(type: "INTEGER", nullable: true),
                    Height = table.Column<int>(type: "INTEGER", nullable: true),
                    BitRate = table.Column<long>(type: "INTEGER", nullable: true),
                    Channels = table.Column<long>(type: "INTEGER", nullable: true),
                    ChannelLayout = table.Column<string>(
                        type: "TEXT",
                        maxLength: 256,
                        nullable: true
                    ),
                    SampleRate = table.Column<long>(type: "INTEGER", nullable: true),
                    Source = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    StartTime = table.Column<int>(type: "INTEGER", nullable: true),
                    EndTime = table.Column<int>(type: "INTEGER", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VideoFileStreams", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VideoFileStreams_VideoFiles_VideoFileId",
                        column: x => x.VideoFileId,
                        principalTable: "VideoFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VideoFiles_FolderId",
                table: "VideoFiles",
                column: "FolderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_VideoFileStreams_VideoFileId_Kind",
                table: "VideoFileStreams",
                columns: new[] { "VideoFileId", "Kind" }
            );

            // A Share that names no folder, readable or not, leaves the key empty.
            migrationBuilder.Sql(
                """
                UPDATE "VideoFiles"
                SET "FolderId" = (
                    SELECT "Folders"."Id" FROM "Folders" WHERE "Folders"."Id" = upper("VideoFiles"."Share")
                );
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "VideoFileStreams");

            migrationBuilder.DropIndex(name: "IX_VideoFiles_FolderId", table: "VideoFiles");

            migrationBuilder.Sql("ALTER TABLE \"VideoFiles\" DROP COLUMN \"FolderId\";");
        }
    }
}
