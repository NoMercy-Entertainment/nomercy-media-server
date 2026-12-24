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

using System.Globalization;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The name of the one thing a card or a row shows: "movie/11". A change names it the same way.</summary>
public static class Shown
{
    // SQLite writes the id of a record in capitals, an event writes it in small letters.
    public static string As(string kind, string id) => $"{kind}/{id}".ToLowerInvariant();

    public static string As(string kind, int id) =>
        As(kind, id.ToString(CultureInfo.InvariantCulture));

    /// <summary>The id in a thing of this kind; empty for a thing of another kind and for none.</summary>
    public static int[] NumbersOf(string? thing, string kind) =>
        thing?.Split('/') switch
        {
            [{ } found, { } id]
                when found == kind
                    && int.TryParse(
                        id,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int number
                    ) => [number],
            _ => [],
        };
}
