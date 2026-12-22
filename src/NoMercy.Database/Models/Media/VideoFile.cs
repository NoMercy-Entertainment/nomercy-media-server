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

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NoMercy.Database.Infrastructure;

namespace NoMercy.Database.Models.Media;

[PrimaryKey(nameof(Id))]
[Index(nameof(Filename), nameof(HostFolder), IsUnique = true)]
[Index(nameof(Folder))]
[Index(nameof(FolderId))]
[Index(nameof(Quality))]
[Index(nameof(Duration))]
[Index(nameof(MovieId), nameof(Folder))]
[Index(nameof(EpisodeId), nameof(Folder))]
public class VideoFile : VideoTracks
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public Ulid Id { get; set; } = Ulid.NewUlid();

    [JsonProperty("duration")]
    public string? Duration { get; set; }

    [JsonProperty("filename")]
    public string Filename
    {
        get;
        set => field = PathNormalizer.Normalize(value);
    } = string.Empty;

    [JsonProperty("folder")]
    public string? Folder
    {
        get;
        set => field = PathNormalizer.NormalizeNullable(value);
    }

    [JsonProperty("host_folder")]
    public string HostFolder
    {
        get;
        set => field = PathNormalizer.Normalize(value);
    } = string.Empty;

    [JsonProperty("languages")]
    public string Languages { get; set; } = string.Empty;

    [JsonProperty("quality")]
    public string Quality { get; set; } = string.Empty;

    /// <summary>The library folder <see cref="Share"/> names; null once that folder is gone.</summary>
    [JsonIgnore]
    public Ulid? FolderId { get; set; }

    [JsonProperty("share")]
    public string Share { get; set; } = string.Empty;

    [JsonProperty("subtitles")]
    public string? Subtitles { get; set; }

    [JsonProperty("episode_id")]
    public int? EpisodeId { get; set; }
    public Episode? Episode { get; set; }

    [JsonProperty("last_episode_number")]
    public int? LastEpisodeNumber { get; set; }

    [JsonProperty("movie_id")]
    public int? MovieId { get; set; }
    public Movie? Movie { get; set; }

    [JsonProperty("metadata_id")]
    public Ulid? MetadataId { get; set; }
    public Metadata? Metadata { get; set; }

    [JsonProperty("user_data")]
    public ICollection<UserData> UserData { get; set; } = [];
}
