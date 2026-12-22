using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class CascadeTitleDeletes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Casts_Roles_RoleId",
                table: "Casts");

            migrationBuilder.DropForeignKey(
                name: "FK_CollectionLibrary_Collections_CollectionId",
                table: "CollectionLibrary");

            migrationBuilder.DropForeignKey(
                name: "FK_CollectionMovie_Collections_CollectionId",
                table: "CollectionMovie");

            migrationBuilder.DropForeignKey(
                name: "FK_CollectionUser_Collections_CollectionId",
                table: "CollectionUser");

            migrationBuilder.DropForeignKey(
                name: "FK_Images_Casts_CastId",
                table: "Images");

            migrationBuilder.DropForeignKey(
                name: "FK_Images_Collections_CollectionId",
                table: "Images");

            migrationBuilder.DropForeignKey(
                name: "FK_Images_Crews_CrewId",
                table: "Images");

            migrationBuilder.DropForeignKey(
                name: "FK_PlaybackPreferences_Collections_CollectionId",
                table: "PlaybackPreferences");

            migrationBuilder.DropForeignKey(
                name: "FK_Roles_GuestStars_GuestStarId",
                table: "Roles");

            migrationBuilder.DropForeignKey(
                name: "FK_Translations_Collections_CollectionId",
                table: "Translations");

            migrationBuilder.DropForeignKey(
                name: "FK_UserData_Collections_CollectionId",
                table: "UserData");

            migrationBuilder.DropForeignKey(
                name: "FK_UserData_SpecialItems_SpecialItemId",
                table: "UserData");

            migrationBuilder.AddForeignKey(
                name: "FK_Casts_Roles_RoleId",
                table: "Casts",
                column: "RoleId",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionLibrary_Collections_CollectionId",
                table: "CollectionLibrary",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionMovie_Collections_CollectionId",
                table: "CollectionMovie",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionUser_Collections_CollectionId",
                table: "CollectionUser",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_Casts_CastId",
                table: "Images",
                column: "CastId",
                principalTable: "Casts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_Collections_CollectionId",
                table: "Images",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_Crews_CrewId",
                table: "Images",
                column: "CrewId",
                principalTable: "Crews",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PlaybackPreferences_Collections_CollectionId",
                table: "PlaybackPreferences",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Roles_GuestStars_GuestStarId",
                table: "Roles",
                column: "GuestStarId",
                principalTable: "GuestStars",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Translations_Collections_CollectionId",
                table: "Translations",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_UserData_Collections_CollectionId",
                table: "UserData",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_UserData_SpecialItems_SpecialItemId",
                table: "UserData",
                column: "SpecialItemId",
                principalTable: "SpecialItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Casts_Roles_RoleId",
                table: "Casts");

            migrationBuilder.DropForeignKey(
                name: "FK_CollectionLibrary_Collections_CollectionId",
                table: "CollectionLibrary");

            migrationBuilder.DropForeignKey(
                name: "FK_CollectionMovie_Collections_CollectionId",
                table: "CollectionMovie");

            migrationBuilder.DropForeignKey(
                name: "FK_CollectionUser_Collections_CollectionId",
                table: "CollectionUser");

            migrationBuilder.DropForeignKey(
                name: "FK_Images_Casts_CastId",
                table: "Images");

            migrationBuilder.DropForeignKey(
                name: "FK_Images_Collections_CollectionId",
                table: "Images");

            migrationBuilder.DropForeignKey(
                name: "FK_Images_Crews_CrewId",
                table: "Images");

            migrationBuilder.DropForeignKey(
                name: "FK_PlaybackPreferences_Collections_CollectionId",
                table: "PlaybackPreferences");

            migrationBuilder.DropForeignKey(
                name: "FK_Roles_GuestStars_GuestStarId",
                table: "Roles");

            migrationBuilder.DropForeignKey(
                name: "FK_Translations_Collections_CollectionId",
                table: "Translations");

            migrationBuilder.DropForeignKey(
                name: "FK_UserData_Collections_CollectionId",
                table: "UserData");

            migrationBuilder.DropForeignKey(
                name: "FK_UserData_SpecialItems_SpecialItemId",
                table: "UserData");

            migrationBuilder.AddForeignKey(
                name: "FK_Casts_Roles_RoleId",
                table: "Casts",
                column: "RoleId",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionLibrary_Collections_CollectionId",
                table: "CollectionLibrary",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionMovie_Collections_CollectionId",
                table: "CollectionMovie",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CollectionUser_Collections_CollectionId",
                table: "CollectionUser",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_Casts_CastId",
                table: "Images",
                column: "CastId",
                principalTable: "Casts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_Collections_CollectionId",
                table: "Images",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Images_Crews_CrewId",
                table: "Images",
                column: "CrewId",
                principalTable: "Crews",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PlaybackPreferences_Collections_CollectionId",
                table: "PlaybackPreferences",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Roles_GuestStars_GuestStarId",
                table: "Roles",
                column: "GuestStarId",
                principalTable: "GuestStars",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Translations_Collections_CollectionId",
                table: "Translations",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserData_Collections_CollectionId",
                table: "UserData",
                column: "CollectionId",
                principalTable: "Collections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserData_SpecialItems_SpecialItemId",
                table: "UserData",
                column: "SpecialItemId",
                principalTable: "SpecialItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
