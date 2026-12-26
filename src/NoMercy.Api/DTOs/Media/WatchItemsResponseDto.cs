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

namespace NoMercy.Api.DTOs.Media;

/// <summary>One part of a title's playlist. The items are the ones of the old playlist call.</summary>
public sealed record WatchItemsResponseDto
{
    [JsonProperty("data")]
    public required List<VideoPlaylistResponseDto> Data { get; init; }

    /// <summary>How many items the whole playlist holds.</summary>
    [JsonProperty("total")]
    public required int Total { get; init; }

    /// <summary>Where the start item sits in <see cref="Data"/>; only the first part names it.</summary>
    [JsonProperty("start_index")]
    public int? StartIndex { get; init; }

    [JsonProperty("previous_cursor")]
    public string? PreviousCursor { get; init; }

    [JsonProperty("next_cursor")]
    public string? NextCursor { get; init; }
}
