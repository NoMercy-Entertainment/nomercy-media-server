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

/// <summary>One item of a playlist, however many files it has, with the values that order it.</summary>
public sealed record PlacedItem
{
    public required int ItemId { get; init; }
    public required bool AfterTheRest { get; init; }
    public required DateTime? Date { get; init; }
    public required long Place { get; init; }
}
