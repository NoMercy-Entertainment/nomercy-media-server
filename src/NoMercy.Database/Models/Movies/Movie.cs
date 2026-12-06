// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NoMercy.Database.Infrastructure;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Models.Movies;

[PrimaryKey(nameof(Id))]
[Index(nameof(Title))]
[Index(nameof(TitleSort))]
[Index(nameof(LibraryId))]
[Index(nameof(ImdbId))]
[Index(nameof(ReleaseDate))]
[Index(nameof(LibraryId), nameof(TitleSort))]
[Index(nameof(CreatedAt))]
[Index(nameof(LibraryId), nameof(CreatedAt))]
public class Movie : ColorPaletteTimeStamps, IHasLibrary
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("title_sort")]
    public string TitleSort { get; set; } = string.Empty;

    [JsonProperty("duration")]
    public int? Duration { get; set; }

    [JsonProperty("show")]
    public bool Show { get; set; }

    [JsonProperty("folder")]
    public string? Folder
    {
        get;
        set => field = PathNormalizer.NormalizeNullable(value);
    }

    [JsonProperty("adult")]
    public bool Adult { get; set; }

    [JsonProperty("backdrop")]
    public string? Backdrop { get; set; }

    [JsonProperty("budget")]
    public int? Budget { get; set; }

    [JsonProperty("homepage")]
    public string? Homepage { get; set; }

    [JsonProperty("imdb_id")]
    public string? ImdbId { get; set; }

    [JsonProperty("original_title")]
    public string? OriginalTitle { get; set; }

    [JsonProperty("original_language")]
    public string? OriginalLanguage { get; set; }

    [JsonProperty("origin_country")]
    public string? OriginCountry { get; set; }

    [MaxLength(4096)]
    [JsonProperty("overview")]
    public string? Overview { get; set; }

    [JsonProperty("popularity")]
    public double? Popularity { get; set; }

    [JsonProperty("poster")]
    public string? Poster { get; set; }

    [JsonProperty("release_date")]
    public DateTime? ReleaseDate { get; set; }

    [JsonProperty("revenue")]
    public long? Revenue { get; set; }

    [JsonProperty("runtime")]
    public int? Runtime { get; set; }

    [JsonProperty("status")]
    public string? Status { get; set; }

    [JsonProperty("tagline")]
    public string? Tagline { get; set; }

    [JsonProperty("trailer")]
    public string? Trailer { get; set; }

    [JsonProperty("video")]
    public string? Video { get; set; }

    [JsonProperty("vote_average")]
    public double? VoteAverage { get; set; }

    [JsonProperty("vote_count")]
    public int? VoteCount { get; set; }

    [JsonProperty("library_id")]
    public Ulid LibraryId { get; set; }
    public Library Library { get; set; } = null!;

    [JsonProperty("alternative_titles")]
    public ICollection<AlternativeTitle> AlternativeTitles { get; set; } = [];

    [JsonProperty("cast")]
    public ICollection<Cast> Cast { get; set; } = [];

    [JsonProperty("certifications")]
    public ICollection<CertificationMovie> CertificationMovies { get; set; } = [];

    [JsonProperty("crew")]
    public ICollection<Crew> Crew { get; set; } = [];

    [JsonProperty("genre")]
    public ICollection<GenreMovie> GenreMovies { get; set; } = [];

    [JsonProperty("anime_themes")]
    public ICollection<AnimeThemeMovie> AnimeThemeMovies { get; set; } = [];

    [JsonProperty("anime_demographics")]
    public ICollection<AnimeDemographicMovie> AnimeDemographicMovies { get; set; } = [];

    [JsonProperty("anime_seasons")]
    public ICollection<AnimeSeasonMovie> AnimeSeasonMovies { get; set; } = [];

    [JsonProperty("keywords")]
    public ICollection<KeywordMovie> KeywordMovies { get; set; } = [];

    [JsonProperty("media")]
    public ICollection<Media.Media> Media { get; set; } = [];

    [JsonProperty("images")]
    public ICollection<Image> Images { get; set; } = [];

    [JsonProperty("seasons")]
    public ICollection<Season> Seasons { get; set; } = [];

    [JsonProperty("translations")]
    public ICollection<Translation> Translations { get; set; } = [];

    [JsonProperty("user_data")]
    public ICollection<UserData> UserData { get; set; } = [];

    [JsonIgnore]
    public ICollection<WatchListItem> WatchListItems { get; set; } = [];

    [InverseProperty("MovieFrom")]
    public ICollection<Recommendation> RecommendationFrom { get; set; } = [];

    [InverseProperty("MovieTo")]
    public ICollection<Recommendation> RecommendationTo { get; set; } = [];

    [InverseProperty("MovieFrom")]
    public ICollection<Similar> SimilarFrom { get; set; } = [];

    [InverseProperty("MovieTo")]
    public ICollection<Similar> SimilarTo { get; set; } = [];

    [JsonProperty("movie_user")]
    public ICollection<MovieUser> MovieUser { get; set; } = [];

    [JsonProperty("video_files")]
    public ICollection<VideoFile> VideoFiles { get; set; } = [];

    [JsonProperty("playback_preferences")]
    public ICollection<PlaybackPreference> PlaybackPreferences { get; set; } = [];

    [JsonProperty("watch_providers")]
    public ICollection<WatchProviderMedia> WatchProviderMedia { get; set; } = [];

    [JsonProperty("companies")]
    public ICollection<CompanyMovie> CompaniesMovies { get; set; } = [];

    public string CreateFolderName()
    {
        return string.Concat([Title.CleanFileName().Shorten(), ".(", ReleaseDate.ParseYear(), ")"])
            .CleanFileName();
    }

    public string CreateTitle()
    {
        return string.Concat([Title, " (", ReleaseDate.ParseYear(), ") NoMercy"]);
    }

    public string CreateFileName()
    {
        return string.Concat([
            Title.CleanFileName().Shorten(),
            ".(",
            ReleaseDate.ParseYear(),
            ").NoMercy",
        ]);
    }
}
