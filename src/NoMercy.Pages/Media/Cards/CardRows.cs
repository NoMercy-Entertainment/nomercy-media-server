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

namespace NoMercy.Pages.Media.Cards;

/// <summary>A titled row of cards that a page leaves out while it holds none.</summary>
public static class CardRows
{
    public static NMCarousel? From(string title, IEnumerable<PageCard> cards)
    {
        List<NMCard> items = [.. cards.Select(KitCards.Card)];

        return items.Count switch
        {
            0 => null,
            _ => new NMCarousel().WithTitle(title).WithItems(items),
        };
    }
}
