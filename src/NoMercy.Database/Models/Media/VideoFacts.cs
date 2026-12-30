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

/// <summary>What ffprobe stated about one picture. Null means that it did not say.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record VideoFacts
{
    /// <summary>The codec by its name in the playback contract, for example H265.</summary>
    [JsonProperty("codec")]
    public string? Codec { get; init; }

    [JsonProperty("profile")]
    public string? Profile { get; init; }

    [JsonProperty("level")]
    public string? Level { get; init; }

    [JsonProperty("width")]
    public int? Width { get; init; }

    [JsonProperty("height")]
    public int? Height { get; init; }

    /// <summary>The width on screen. Null when it equals <see cref="Width"/>: square pixels, not rotated.</summary>
    [JsonProperty("display_width")]
    public int? DisplayWidth { get; init; }

    [JsonProperty("display_height")]
    public int? DisplayHeight { get; init; }

    [JsonProperty("frame_rate")]
    public double? FrameRate { get; init; }

    [JsonProperty("bit_depth")]
    public int? BitDepth { get; init; }

    [JsonProperty("chroma")]
    public string? Chroma { get; init; }

    [JsonProperty("range")]
    public string? Range { get; init; }

    [JsonProperty("hdr_version")]
    public string? HdrVersion { get; init; }

    [JsonProperty("interlaced")]
    public bool? Interlaced { get; init; }

    [JsonProperty("bitrate_kbps")]
    public int? BitrateKbps { get; init; }
}
