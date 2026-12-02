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

namespace NoMercy.Api.Hubs;

/// <summary>
/// The <c>CastDeviceState</c> videoHub event: what a casting device reports about
/// itself, relayed to the same user's other connections.
/// </summary>
public class CastDeviceStateDto
{
    [JsonProperty("device_id")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonProperty("video_id")]
    public string VideoId { get; set; } = string.Empty;

    [JsonProperty("tmdb_id")]
    public int TmdbId { get; set; }

    [JsonProperty("playlist_type")]
    public string PlaylistType { get; set; } = string.Empty;

    [JsonProperty("time")]
    public int Time { get; set; }

    [JsonProperty("play_state")]
    public bool? PlayState { get; set; }

    [JsonProperty("audio")]
    public string Audio { get; set; } = string.Empty;

    [JsonProperty("subtitle")]
    public string Subtitle { get; set; } = string.Empty;

    /// <summary>The subtitle's kind (full, signs, ...): two tracks can share a language.</summary>
    [JsonProperty("subtitle_type")]
    public string SubtitleType { get; set; } = string.Empty;
}
