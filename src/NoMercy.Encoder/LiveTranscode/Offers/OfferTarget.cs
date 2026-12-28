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

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Something the server can make while it plays.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record OfferTarget
{
    public const string Copy = "copy";
    public const string Encode = "encode";

    [JsonProperty("id")]
    public required string Id { get; init; }

    /// <summary>Set only when it is made from another file than the one of the offer.</summary>
    [JsonProperty("file_id")]
    public string? FileId { get; init; }

    [JsonProperty("container")]
    public required string Container { get; init; }

    /// <summary>Picture and sound together.</summary>
    [JsonProperty("bitrate_kbps")]
    public int? BitrateKbps { get; init; }

    [JsonProperty("video_action")]
    public required string VideoAction { get; init; }

    [JsonProperty("sound_action")]
    public required string SoundAction { get; init; }

    /// <summary>True when the server makes it slower than it plays, else null: false is not in the contract.</summary>
    [JsonProperty("slow")]
    public bool? Slow { get; init; }

    [JsonProperty("video")]
    public OfferVideo? Video { get; init; }

    [JsonProperty("sound")]
    public required List<OfferSound> Sound { get; init; }
}
