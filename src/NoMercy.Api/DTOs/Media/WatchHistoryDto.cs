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

using Newtonsoft.Json;
using NoMercy.Database.Queries.Progress;

namespace NoMercy.Api.DTOs.Media;

public record WatchHistoryDto
{
    [JsonProperty("watched")]
    public bool Watched { get; init; }

    [JsonProperty("play_count")]
    public int PlayCount { get; init; }

    [JsonProperty("last_watched_at")]
    public DateTime? LastWatchedAt { get; init; }

    public static WatchHistoryDto From(WatchStatus status) =>
        new()
        {
            Watched = status.Watched,
            PlayCount = status.PlayCount,
            LastWatchedAt = status.LastWatchedAt,
        };
}
