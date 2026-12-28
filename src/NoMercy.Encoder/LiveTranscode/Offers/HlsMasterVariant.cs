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

using NoMercy.Database.Models.Media;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>What a master playlist states about one picture. Null means that it did not say.</summary>
public sealed record HlsMasterVariant
{
    public required string Uri { get; init; }

    public required VideoFacts Video { get; init; }

    /// <summary>The codec as the playlist writes it, for example hvc1.2.4.L120.90.</summary>
    public string? CodecTag { get; init; }

    /// <summary>Picture and sound together.</summary>
    public int? TotalKbps { get; init; }

    public List<HlsMasterSound> Sound { get; init; } = [];
}
