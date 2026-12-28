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

/// <summary>What the server has of one item, and what it can make of it. The player chooses.</summary>
[JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
public sealed record PlaybackOffer
{
    public const int ContractVersion = 1;

    [JsonProperty("contract")]
    public int Contract { get; init; } = ContractVersion;

    [JsonProperty("offer_id")]
    public required string OfferId { get; init; }

    [JsonProperty("file_id")]
    public required string FileId { get; init; }

    /// <summary>The other files of the same item. Null when every version comes from <see cref="FileId"/>.</summary>
    [JsonProperty("files")]
    public List<OfferFile>? Files { get; init; }

    [JsonProperty("versions")]
    public required List<OfferVersion> Versions { get; init; }

    [JsonProperty("targets")]
    public required List<OfferTarget> Targets { get; init; }

    [JsonProperty("no_targets_reason")]
    public string? NoTargetsReason { get; init; }
}
