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
using NoMercy.Database.Models.Media;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>One sound track of a version or a target.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record OfferSound
{
    [JsonProperty("codec")]
    public required string Codec { get; init; }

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

    [JsonProperty("unknown")]
    public List<string>? Unknown { get; init; }

    /// <returns>Null when the codec is not known: such a track cannot be offered.</returns>
    public static OfferSound? From(SoundFacts facts) =>
        facts.Codec is { } codec
            ? new()
            {
                Codec = codec,
                Version = facts.Version,
                Channels = facts.Channels,
                SampleRateHz = facts.SampleRateHz,
                BitDepth = facts.BitDepth,
                BitrateKbps = facts.BitrateKbps,
                Language = facts.Language,
                Unknown = facts.Channels is null ? ["channels"] : null,
            }
            : null;
}
