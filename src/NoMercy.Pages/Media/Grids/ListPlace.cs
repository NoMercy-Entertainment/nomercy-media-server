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

using NoMercy.Database.Queries.Playlists;

namespace NoMercy.Pages.Media.Grids;

/// <summary>One title of a list between its neighbors; the first has none above it, the last none below.</summary>
public sealed record ListPlace(ListItemRow Item, ListItemRow? Above, ListItemRow? Below)
{
    public static List<ListPlace> Of(IReadOnlyList<ListItemRow> items) =>
        [
            .. items.Select(
                (item, index) =>
                    new ListPlace(
                        item,
                        items.ElementAtOrDefault(index - 1),
                        items.ElementAtOrDefault(index + 1)
                    )
            ),
        ];
}
