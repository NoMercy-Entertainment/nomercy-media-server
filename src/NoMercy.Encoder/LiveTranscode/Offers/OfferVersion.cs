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

/// <summary>Something that exists on disk and plays without an encode.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record OfferVersion
{
    [JsonProperty("id")]
    public required string Id { get; init; }

    /// <summary>Set only when it is another file than the one of the offer.</summary>
    [JsonProperty("file_id")]
    public string? FileId { get; init; }

    [JsonProperty("url")]
    public required string Url { get; init; }

    /// <summary>The URI line of this picture in the master playlist at <see cref="Url"/>.</summary>
    [JsonProperty("variant_uri")]
    public string? VariantUri { get; init; }

    [JsonProperty("container")]
    public required string Container { get; init; }

    /// <summary>Picture and sound together.</summary>
    [JsonProperty("bitrate_kbps")]
    public int? BitrateKbps { get; init; }

    [JsonProperty("video")]
    public OfferVideo? Video { get; init; }

    [JsonProperty("sound")]
    public required List<OfferSound> Sound { get; init; }
}
