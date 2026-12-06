using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class BackfillUserAllLibraries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A person linked to every library was "all libraries" before the flag existed.
            migrationBuilder.Sql(
                """
                UPDATE Users SET AllLibraries = 1
                WHERE EXISTS (SELECT 1 FROM Libraries)
                  AND NOT EXISTS (
                    SELECT 1 FROM Libraries
                    WHERE NOT EXISTS (
                      SELECT 1 FROM LibraryUser
                      WHERE LibraryUser.LibraryId = Libraries.Id AND LibraryUser.UserId = Users.Id));
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the flag was false for everyone before, and AddUserAllLibraries.Down drops it.
        }
    }
}
