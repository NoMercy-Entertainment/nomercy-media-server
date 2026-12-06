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

namespace NoMercy.Database.Models.TvShows;

[PrimaryKey(nameof(Id))]
[Index(nameof(Title))]
[Index(nameof(TitleSort))]
[Index(nameof(LibraryId))]
[Index(nameof(ImdbId))]
[Index(nameof(TvdbId))]
[Index(nameof(FirstAirDate))]
[Index(nameof(LibraryId), nameof(TitleSort))]
[Index(nameof(CreatedAt))]
[Index(nameof(LibraryId), nameof(CreatedAt))]
public class Tv : ColorPaletteTimeStamps, IHasLibrary
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("titleSort")]
    public string TitleSort { get; set; } = string.Empty;

    [JsonProperty("have_episodes")]
    public int? HaveEpisodes { get; set; }

    [JsonProperty("folder")]
    public string? Folder
    {
        get;
        set => field = PathNormalizer.NormalizeNullable(value);
    }

    [JsonProperty("backdrop")]
    public string? Backdrop { get; set; }

    [JsonProperty("duration")]
    public int? Duration { get; set; }

    [JsonProperty("first_air_date")]
    public DateTime? FirstAirDate { get; set; }

    [JsonProperty("homepage")]
    public string? Homepage { get; set; }

    [JsonProperty("imdb_id")]
    public string? ImdbId { get; set; }

    [JsonProperty("in_production")]
    public bool? InProduction { get; set; }

    [JsonProperty("last_episode_to_air")]
    public int? LastEpisodeToAir { get; set; }

    [JsonProperty("media_type")]
    public string? MediaType { get; set; }

    [JsonProperty("next_episode_to_air")]
    public int? NextEpisodeToAir { get; set; }

    [JsonProperty("number_of_items")]
    public int NumberOfEpisodes { get; set; }

    [JsonProperty("number_of_seasons")]
    public int? NumberOfSeasons { get; set; }

    [JsonProperty("origin_country")]
    public string? OriginCountry { get; set; }

    [JsonProperty("original_language")]
    public string? OriginalLanguage { get; set; }

    [MaxLength(4096)]
    [JsonProperty("overview")]
    public string? Overview { get; set; }

    [JsonProperty("popularity")]
    public double? Popularity { get; set; }

    [JsonProperty("poster")]
    public string? Poster { get; set; }

    [JsonProperty("spoken_languages")]
    public string? SpokenLanguages { get; set; }

    [JsonProperty("status")]
    public string? Status { get; set; }

    [JsonProperty("tagline")]
    public string? Tagline { get; set; }

    [JsonProperty("trailer")]
    public string? Trailer { get; set; }

    [JsonProperty("tvdb_id")]
    public int? TvdbId { get; set; }

    [JsonProperty("type")]
    public string? Type { get; set; }

    [JsonProperty("vote_average")]
    public double? VoteAverage { get; set; }

    [JsonProperty("vote_count")]
    public int? VoteCount { get; set; }

    [JsonProperty("library_id")]
    public Ulid LibraryId { get; set; }
    public Library Library { get; set; } = null!;

    [JsonProperty("alternative_titles")]
    public ICollection<AlternativeTitle> AlternativeTitles { get; set; } = [];

    [JsonProperty("casts")]
    public ICollection<Cast> Cast { get; set; } = [];

    [JsonProperty("certifications")]
    public ICollection<CertificationTv> CertificationTvs { get; set; } = [];

    [JsonProperty("crews")]
    public ICollection<Crew> Crew { get; set; } = [];

    [JsonProperty("creators")]
    public ICollection<Creator> Creators { get; set; } = [];

    [JsonProperty("genres")]
    public ICollection<GenreTv> GenreTvs { get; set; } = [];

    [JsonProperty("anime_themes")]
    public ICollection<AnimeThemeTv> AnimeThemeTvs { get; set; } = [];

    [JsonProperty("anime_demographics")]
    public ICollection<AnimeDemographicTv> AnimeDemographicTvs { get; set; } = [];

    [JsonProperty("anime_seasons")]
    public ICollection<AnimeSeasonTv> AnimeSeasonTvs { get; set; } = [];

    [JsonProperty("keywords")]
    public ICollection<KeywordTv> KeywordTvs { get; set; } = [];

    [JsonProperty("medias")]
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

    [JsonProperty("episodes")]
    public ICollection<Episode> Episodes { get; set; } = [];

    [InverseProperty("TvFrom")]
    public ICollection<Recommendation> RecommendationFrom { get; set; } = [];

    [InverseProperty("TvTo")]
    public ICollection<Recommendation> RecommendationTo { get; set; } = [];

    [InverseProperty("TvFrom")]
    public ICollection<Similar> SimilarFrom { get; set; } = [];

    [InverseProperty("TvTo")]
    public ICollection<Similar> SimilarTo { get; set; } = [];

    [JsonProperty("tv_user")]
    public ICollection<TvUser> TvUser { get; set; } = [];

    [JsonProperty("playback_preferences")]
    public ICollection<PlaybackPreference> PlaybackPreferences { get; set; } = [];

    [JsonProperty("watch_providers")]
    public ICollection<WatchProviderMedia> WatchProviderMedia { get; set; } = [];

    [JsonProperty("networks")]
    public ICollection<NetworkTv> NetworkTvs { get; set; } = [];

    [JsonProperty("companies")]
    public ICollection<CompanyTv> CompaniesTvs { get; set; } = [];

    public string CreateFolderName()
    {
        return "/"
            + string.Concat(Title.CleanFileName().Shorten(), ".(", FirstAirDate.ParseYear(), ")")
                .CleanFileName();
    }
}
