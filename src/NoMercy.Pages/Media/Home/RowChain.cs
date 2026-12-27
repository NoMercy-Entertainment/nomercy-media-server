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
internal sealed record RowChain(List<string> Rows, bool HasContinue)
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

    private (string? Previous, string? Next) NeighboursOf(string id) =>
        Rows.IndexOf(id) switch
        {
            _ when id == ContinueId => (Rows.LastOrDefault(), Rows.FirstOrDefault()),
            < 0 => (null, null),
            int index => (
                Rows.ElementAtOrDefault(index - 1) ?? Around,
                Rows.ElementAtOrDefault(index + 1) ?? Around
            ),
        };

    // What stands before the first row and after the last one.
    private string? Around =>
        HasContinue switch
        {
            true => ContinueId,
            false => null,
        };
}
