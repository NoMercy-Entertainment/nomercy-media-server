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

namespace NoMercy.Pages.Media.Grids;

/// <summary>The two items of a list that trade places.</summary>
public sealed record ListSwap
{
    [JsonProperty("item")]
    public required Ulid Item { get; init; }

    [JsonProperty("with")]
    public required Ulid With { get; init; }
}
