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

using NoMercy.Kit.Own;

namespace NoMercy.Pages.Media.Home;

/// <summary>
/// The skip links between the home's rows, as on today's home: the rows form a circle that runs
/// through the continue row. A row left out of the page is never named.
/// </summary>
internal sealed record RowChain(IReadOnlyList<string> Rows, bool HasContinue)
{
    public const string ContinueId = "continue";

    public NMCarousel Link(NMCarousel carousel, string id)
    {
        (string? previous, string? next) = NeighboursOf(id);
        carousel.WithId(id);
        if (previous is not null)
            carousel.WithPreviousId(previous);
        if (next is not null)
            carousel.WithNextId(next);

        return carousel;
    }

    private (string? Previous, string? Next) NeighboursOf(string id)
    {
        if (id == ContinueId)
            return Rows.Count == 0 ? (null, null) : (Rows[^1], Rows[0]);

        string? around = HasContinue ? ContinueId : null;
        int index = Rows.ToList().IndexOf(id);
        if (index < 0)
            return (null, null);

        return (
            index == 0 ? around : Rows[index - 1],
            index == Rows.Count - 1 ? around : Rows[index + 1]
        );
    }
}
