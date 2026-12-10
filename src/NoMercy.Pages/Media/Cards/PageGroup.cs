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

namespace NoMercy.Pages.Media.Cards;

/// <summary>One group as a group card draws it: an anime theme, demographic or season.</summary>
public sealed record PageGroup
{
    public const string PosterShape = "poster";

    public required string Kind { get; init; }
    public required string Title { get; init; }
    public required string Link { get; init; }

    /// <summary>The season name (winter, spring, summer, fall) of a season group, with its <see cref="Year"/>.</summary>
    public string? Season { get; init; }
    public int? Year { get; init; }
    public string? Overview { get; init; }
    public required string Icon { get; init; }
    public required string AccentColor { get; init; }
    public string ItemShape { get; init; } = PosterShape;
    public required object ItemPosters { get; init; }
    public required int HaveItems { get; init; }
    public required int NumberOfItems { get; init; }
}
