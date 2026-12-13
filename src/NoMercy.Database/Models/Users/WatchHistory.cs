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

namespace NoMercy.Database.Models.Users;

/// <summary>
/// One finished play of a video file by a user. It is kept apart from <see cref="UserData"/>,
/// which only holds the resume point, so the watched mark and the play count survive the
/// resume point being hidden. The file and title ids carry no foreign key on purpose: the
/// history outlives a rescan that replaces the file.
/// </summary>
[PrimaryKey(nameof(Id))]
[Index(nameof(UserId), nameof(VideoFileId))]
[Index(nameof(UserId), nameof(MovieId))]
[Index(nameof(UserId), nameof(TvId))]
[Index(nameof(UserId), nameof(CollectionId))]
[Index(nameof(UserId), nameof(SpecialId))]
public class WatchHistory : Timestamps
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [JsonProperty("id")]
    public Ulid Id { get; set; } = Ulid.NewUlid();

    [JsonProperty("user_id")]
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    [JsonProperty("video_file_id")]
    public Ulid VideoFileId { get; set; }

    [JsonProperty("type")]
    public string Type { get; set; } = string.Empty;

    [JsonProperty("movie_id")]
    public int? MovieId { get; set; }

    [JsonProperty("tv_id")]
    public int? TvId { get; set; }

    [JsonProperty("episode_id")]
    public int? EpisodeId { get; set; }

    [JsonProperty("collection_id")]
    public int? CollectionId { get; set; }

    [JsonProperty("special_id")]
    public Ulid? SpecialId { get; set; }

    [JsonProperty("finished_at")]
    public DateTime FinishedAt { get; set; } = DateTime.UtcNow;
}
