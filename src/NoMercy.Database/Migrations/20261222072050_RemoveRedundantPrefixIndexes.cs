using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoMercy.Database.Migrations
{
    /// <inheritdoc />
    public partial class RemoveRedundantPrefixIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VisualizerUsers_VisualizerId",
                table: "VisualizerUsers");

            migrationBuilder.DropIndex(
                name: "IX_VideoFiles_EpisodeId",
                table: "VideoFiles");

            migrationBuilder.DropIndex(
                name: "IX_VideoFiles_MovieId",
                table: "VideoFiles");

            migrationBuilder.DropIndex(
                name: "IX_UserData_UserId",
                table: "UserData");

            migrationBuilder.DropIndex(
                name: "IX_UserData_VideoFileId",
                table: "UserData");

            migrationBuilder.DropIndex(
                name: "IX_TvUser_TvId",
                table: "TvUser");

            migrationBuilder.DropIndex(
                name: "IX_Tvs_LibraryId",
                table: "Tvs");

            migrationBuilder.DropIndex(
                name: "IX_Translations_AlbumId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_ArtistId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_CollectionId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_EpisodeId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_GenreId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_MovieId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_PersonId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_ReleaseGroupId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_SeasonId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_Translations_TvId",
                table: "Translations");

            migrationBuilder.DropIndex(
                name: "IX_TrackUser_TrackId",
                table: "TrackUser");

            migrationBuilder.DropIndex(
                name: "IX_Tracks_Filename",
                table: "Tracks");

            migrationBuilder.DropIndex(
                name: "IX_PlaylistTrack_PlaylistId",
                table: "PlaylistTrack");

            migrationBuilder.DropIndex(
                name: "IX_NotificationUser_NotificationId",
                table: "NotificationUser");

            migrationBuilder.DropIndex(
                name: "IX_MusicGenreTrack_GenreId",
                table: "MusicGenreTrack");

            migrationBuilder.DropIndex(
                name: "IX_MusicGenreReleaseGroup_GenreId",
                table: "MusicGenreReleaseGroup");

            migrationBuilder.DropIndex(
                name: "IX_MovieUser_MovieId",
                table: "MovieUser");

            migrationBuilder.DropIndex(
                name: "IX_Movies_LibraryId",
                table: "Movies");

            migrationBuilder.DropIndex(
                name: "IX_LibraryUser_LibraryId",
                table: "LibraryUser");

            migrationBuilder.DropIndex(
                name: "IX_LibraryTv_LibraryId",
                table: "LibraryTv");

            migrationBuilder.DropIndex(
                name: "IX_LibraryTrack_LibraryId",
                table: "LibraryTrack");

            migrationBuilder.DropIndex(
                name: "IX_LibraryMovie_LibraryId",
                table: "LibraryMovie");

            migrationBuilder.DropIndex(
                name: "IX_LanguageLibrary_LanguageId",
                table: "LanguageLibrary");

            migrationBuilder.DropIndex(
                name: "IX_KeywordTv_KeywordId",
                table: "KeywordTv");

            migrationBuilder.DropIndex(
                name: "IX_KeywordMovie_KeywordId",
                table: "KeywordMovie");

            migrationBuilder.DropIndex(
                name: "IX_Images_FilePath",
                table: "Images");

            migrationBuilder.DropIndex(
                name: "IX_GuestStars_CreditId",
                table: "GuestStars");

            migrationBuilder.DropIndex(
                name: "IX_GenreTv_GenreId",
                table: "GenreTv");

            migrationBuilder.DropIndex(
                name: "IX_GenreMovie_GenreId",
                table: "GenreMovie");

            migrationBuilder.DropIndex(
                name: "IX_FolderLibrary_FolderId",
                table: "FolderLibrary");

            migrationBuilder.DropIndex(
                name: "IX_Episodes_TvId_SeasonNumber",
                table: "Episodes");

            migrationBuilder.DropIndex(
                name: "IX_Crews_CreditId",
                table: "Crews");

            migrationBuilder.DropIndex(
                name: "IX_ContentSegments_EpisodeId",
                table: "ContentSegments");

            migrationBuilder.DropIndex(
                name: "IX_CollectionUser_CollectionId",
                table: "CollectionUser");

            migrationBuilder.DropIndex(
                name: "IX_CollectionMovie_CollectionId",
                table: "CollectionMovie");

            migrationBuilder.DropIndex(
                name: "IX_CollectionMovie_MovieId",
                table: "CollectionMovie");

            migrationBuilder.DropIndex(
                name: "IX_CollectionLibrary_CollectionId",
                table: "CollectionLibrary");

            migrationBuilder.DropIndex(
                name: "IX_CertificationTv_CertificationId",
                table: "CertificationTv");

            migrationBuilder.DropIndex(
                name: "IX_CertificationMovie_CertificationId",
                table: "CertificationMovie");

            migrationBuilder.DropIndex(
                name: "IX_Casts_CreditId",
                table: "Casts");

            migrationBuilder.DropIndex(
                name: "IX_ArtistUser_ArtistId",
                table: "ArtistUser");

            migrationBuilder.DropIndex(
                name: "IX_ArtistTrack_ArtistId",
                table: "ArtistTrack");

            migrationBuilder.DropIndex(
                name: "IX_ArtistReleaseGroup_ArtistId",
                table: "ArtistReleaseGroup");

            migrationBuilder.DropIndex(
                name: "IX_ArtistMusicGenre_ArtistId",
                table: "ArtistMusicGenre");

            migrationBuilder.DropIndex(
                name: "IX_ArtistLibrary_ArtistId",
                table: "ArtistLibrary");

            migrationBuilder.DropIndex(
                name: "IX_AnimeThemeTv_AnimeThemeId",
                table: "AnimeThemeTv");

            migrationBuilder.DropIndex(
                name: "IX_AnimeThemeMovie_AnimeThemeId",
                table: "AnimeThemeMovie");

            migrationBuilder.DropIndex(
                name: "IX_AnimeSeasonTv_AnimeSeasonId",
                table: "AnimeSeasonTv");

            migrationBuilder.DropIndex(
                name: "IX_AnimeSeasonMovie_AnimeSeasonId",
                table: "AnimeSeasonMovie");

            migrationBuilder.DropIndex(
                name: "IX_AnimeDemographicTv_AnimeDemographicId",
                table: "AnimeDemographicTv");

            migrationBuilder.DropIndex(
                name: "IX_AnimeDemographicMovie_AnimeDemographicId",
                table: "AnimeDemographicMovie");

            migrationBuilder.DropIndex(
                name: "IX_AlbumUser_AlbumId",
                table: "AlbumUser");

            migrationBuilder.DropIndex(
                name: "IX_AlbumTrack_AlbumId",
                table: "AlbumTrack");

            migrationBuilder.DropIndex(
                name: "IX_AlbumReleaseGroup_AlbumId",
                table: "AlbumReleaseGroup");

            migrationBuilder.DropIndex(
                name: "IX_AlbumMusicGenre_AlbumId",
                table: "AlbumMusicGenre");

            migrationBuilder.DropIndex(
                name: "IX_AlbumLibrary_AlbumId",
                table: "AlbumLibrary");

            migrationBuilder.DropIndex(
                name: "IX_AlbumArtist_AlbumId",
                table: "AlbumArtist");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_VisualizerUsers_VisualizerId",
                table: "VisualizerUsers",
                column: "VisualizerId");

            migrationBuilder.CreateIndex(
                name: "IX_VideoFiles_EpisodeId",
                table: "VideoFiles",
                column: "EpisodeId");

            migrationBuilder.CreateIndex(
                name: "IX_VideoFiles_MovieId",
                table: "VideoFiles",
                column: "MovieId");

            migrationBuilder.CreateIndex(
                name: "IX_UserData_UserId",
                table: "UserData",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserData_VideoFileId",
                table: "UserData",
                column: "VideoFileId");

            migrationBuilder.CreateIndex(
                name: "IX_TvUser_TvId",
                table: "TvUser",
                column: "TvId");

            migrationBuilder.CreateIndex(
                name: "IX_Tvs_LibraryId",
                table: "Tvs",
                column: "LibraryId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_AlbumId",
                table: "Translations",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_ArtistId",
                table: "Translations",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_CollectionId",
                table: "Translations",
                column: "CollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_EpisodeId",
                table: "Translations",
                column: "EpisodeId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_GenreId",
                table: "Translations",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_MovieId",
                table: "Translations",
                column: "MovieId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_PersonId",
                table: "Translations",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_ReleaseGroupId",
                table: "Translations",
                column: "ReleaseGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_SeasonId",
                table: "Translations",
                column: "SeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_Translations_TvId",
                table: "Translations",
                column: "TvId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackUser_TrackId",
                table: "TrackUser",
                column: "TrackId");

            migrationBuilder.CreateIndex(
                name: "IX_Tracks_Filename",
                table: "Tracks",
                column: "Filename");

            migrationBuilder.CreateIndex(
                name: "IX_PlaylistTrack_PlaylistId",
                table: "PlaylistTrack",
                column: "PlaylistId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationUser_NotificationId",
                table: "NotificationUser",
                column: "NotificationId");

            migrationBuilder.CreateIndex(
                name: "IX_MusicGenreTrack_GenreId",
                table: "MusicGenreTrack",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_MusicGenreReleaseGroup_GenreId",
                table: "MusicGenreReleaseGroup",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_MovieUser_MovieId",
                table: "MovieUser",
                column: "MovieId");

            migrationBuilder.CreateIndex(
                name: "IX_Movies_LibraryId",
                table: "Movies",
                column: "LibraryId");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryUser_LibraryId",
                table: "LibraryUser",
                column: "LibraryId");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryTv_LibraryId",
                table: "LibraryTv",
                column: "LibraryId");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryTrack_LibraryId",
                table: "LibraryTrack",
                column: "LibraryId");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryMovie_LibraryId",
                table: "LibraryMovie",
                column: "LibraryId");

            migrationBuilder.CreateIndex(
                name: "IX_LanguageLibrary_LanguageId",
                table: "LanguageLibrary",
                column: "LanguageId");

            migrationBuilder.CreateIndex(
                name: "IX_KeywordTv_KeywordId",
                table: "KeywordTv",
                column: "KeywordId");

            migrationBuilder.CreateIndex(
                name: "IX_KeywordMovie_KeywordId",
                table: "KeywordMovie",
                column: "KeywordId");

            migrationBuilder.CreateIndex(
                name: "IX_Images_FilePath",
                table: "Images",
                column: "FilePath");

            migrationBuilder.CreateIndex(
                name: "IX_GuestStars_CreditId",
                table: "GuestStars",
                column: "CreditId");

            migrationBuilder.CreateIndex(
                name: "IX_GenreTv_GenreId",
                table: "GenreTv",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_GenreMovie_GenreId",
                table: "GenreMovie",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_FolderLibrary_FolderId",
                table: "FolderLibrary",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_Episodes_TvId_SeasonNumber",
                table: "Episodes",
                columns: new[] { "TvId", "SeasonNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_Crews_CreditId",
                table: "Crews",
                column: "CreditId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentSegments_EpisodeId",
                table: "ContentSegments",
                column: "EpisodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionUser_CollectionId",
                table: "CollectionUser",
                column: "CollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionMovie_CollectionId",
                table: "CollectionMovie",
                column: "CollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionMovie_MovieId",
                table: "CollectionMovie",
                column: "MovieId");

            migrationBuilder.CreateIndex(
                name: "IX_CollectionLibrary_CollectionId",
                table: "CollectionLibrary",
                column: "CollectionId");

            migrationBuilder.CreateIndex(
                name: "IX_CertificationTv_CertificationId",
                table: "CertificationTv",
                column: "CertificationId");

            migrationBuilder.CreateIndex(
                name: "IX_CertificationMovie_CertificationId",
                table: "CertificationMovie",
                column: "CertificationId");

            migrationBuilder.CreateIndex(
                name: "IX_Casts_CreditId",
                table: "Casts",
                column: "CreditId");

            migrationBuilder.CreateIndex(
                name: "IX_ArtistUser_ArtistId",
                table: "ArtistUser",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_ArtistTrack_ArtistId",
                table: "ArtistTrack",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_ArtistReleaseGroup_ArtistId",
                table: "ArtistReleaseGroup",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_ArtistMusicGenre_ArtistId",
                table: "ArtistMusicGenre",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_ArtistLibrary_ArtistId",
                table: "ArtistLibrary",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeThemeTv_AnimeThemeId",
                table: "AnimeThemeTv",
                column: "AnimeThemeId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeThemeMovie_AnimeThemeId",
                table: "AnimeThemeMovie",
                column: "AnimeThemeId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeSeasonTv_AnimeSeasonId",
                table: "AnimeSeasonTv",
                column: "AnimeSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeSeasonMovie_AnimeSeasonId",
                table: "AnimeSeasonMovie",
                column: "AnimeSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeDemographicTv_AnimeDemographicId",
                table: "AnimeDemographicTv",
                column: "AnimeDemographicId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeDemographicMovie_AnimeDemographicId",
                table: "AnimeDemographicMovie",
                column: "AnimeDemographicId");

            migrationBuilder.CreateIndex(
                name: "IX_AlbumUser_AlbumId",
                table: "AlbumUser",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_AlbumTrack_AlbumId",
                table: "AlbumTrack",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_AlbumReleaseGroup_AlbumId",
                table: "AlbumReleaseGroup",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_AlbumMusicGenre_AlbumId",
                table: "AlbumMusicGenre",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_AlbumLibrary_AlbumId",
                table: "AlbumLibrary",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_AlbumArtist_AlbumId",
                table: "AlbumArtist",
                column: "AlbumId");
        }
    }
}
