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
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Models.TvShows;

[PrimaryKey(nameof(Id))]
[Index(nameof(TvId))]
[Index(nameof(SeasonId))]
[Index(nameof(Title))]
[Index(nameof(EpisodeNumber))]
[Index(nameof(SeasonNumber))]
[Index(nameof(AirDate))]
[Index(nameof(ImdbId))]
[Index(nameof(TvdbId))]
[Index(nameof(TvId), nameof(SeasonNumber))]
[Index(nameof(TvId), [nameof(SeasonNumber), nameof(EpisodeNumber)])]
public class Episode : ColorPaletteTimeStamps
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("title")]
    public string? Title { get; set; }

    [JsonProperty("air_date")]
    public DateTime? AirDate { get; set; }

    [JsonProperty("episode_number")]
    public int EpisodeNumber { get; set; }

    [JsonProperty("imdb_id")]
    public string? ImdbId { get; set; }

    [MaxLength(4096)]
    [JsonProperty("overview")]
    public string? Overview { get; set; }

    [JsonProperty("production_code")]
    public string? ProductionCode { get; set; }

    [JsonProperty("season_number")]
    public int SeasonNumber { get; set; }

    [JsonProperty("still")]
    public string? Still { get; set; }

    [JsonProperty("tvdb_id")]
    public int? TvdbId { get; set; }

    [JsonProperty("vote_average")]
    public float? VoteAverage { get; set; }

    [JsonProperty("vote_count")]
    public int? VoteCount { get; set; }

    [JsonProperty("tv_id")]
    public int TvId { get; set; }
    public Tv Tv { get; set; } = null!;

    [JsonProperty("season_id")]
    public int SeasonId { get; set; }
    public Season Season { get; set; } = null!;

    [JsonProperty("casts")]
    public ICollection<Cast> Cast { get; set; } = [];

    [JsonProperty("crews")]
    public ICollection<Crew> Crew { get; set; } = [];

    [JsonProperty("special_items")]
    public ICollection<SpecialItem> SpecialItems { get; set; } = [];

    [JsonProperty("video_files")]
    public ICollection<VideoFile> VideoFiles { get; set; } = [];

    [JsonProperty("medias")]
    public ICollection<Media.Media> Media { get; set; } = [];

    [JsonProperty("images")]
    public ICollection<Image> Images { get; set; } = [];

    [JsonProperty("guest_stars")]
    public ICollection<GuestStar> GuestStars { get; set; } = [];

    [JsonProperty("translations")]
    public ICollection<Translation> Translations { get; set; } = [];

    public string CreateFolderName()
    {
        return "/"
            + string.Concat([
                    Tv.Title.CleanFileName().Shorten(),
                    ".S",
                    SeasonNumber.ToString("00"),
                    "E",
                    EpisodeNumber.ToString("00"),
                ])
                .CleanFileName();
    }

    public string CreateTitle()
    {
        return string.Concat([
            Tv.Title,
            " S",
            SeasonNumber.ToString("00"),
            "E",
            EpisodeNumber.ToString("00"),
            " ",
            Title,
            " NoMercy",
        ]);
    }

    public string CreateFileName()
    {
        return string.Concat([
                Tv.Title.CleanFileName().Shorten(),
                ".S",
                SeasonNumber.ToString("00"),
                "E",
                EpisodeNumber.ToString("00"),
                ".",
                Title.CleanFileName().Shorten(),
                ".NoMercy",
            ])
            .CleanFileName();
    }
}
