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

namespace NoMercy.Database.Models.Media;

/// <summary>What ffprobe stated about one sound track. Null means that it did not say.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record SoundFacts
{
    /// <summary>The codec by its name in the playback contract, for example Eac3.</summary>
    [JsonProperty("codec")]
    public string? Codec { get; init; }

    [JsonProperty("version")]
    public string? Version { get; init; }

    [JsonProperty("channels")]
    public int? Channels { get; init; }

    [JsonProperty("sample_rate_hz")]
    public int? SampleRateHz { get; init; }

    [JsonProperty("bit_depth")]
    public int? BitDepth { get; init; }

    [JsonProperty("bitrate_kbps")]
    public int? BitrateKbps { get; init; }

    [JsonProperty("language")]
    public string? Language { get; init; }
}
