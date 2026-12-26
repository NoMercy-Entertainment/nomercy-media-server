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

namespace NoMercy.Database.Queries.Progress;

/// <summary>One item of a special with its number among all items, playable or not, counted from 0.</summary>
public sealed record SpecialSlot
{
    public required int? EpisodeId { get; init; }
    public required int? MovieId { get; init; }
    public required int Order { get; init; }
    public required int Index { get; init; }
}
