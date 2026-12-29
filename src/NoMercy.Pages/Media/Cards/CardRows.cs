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

using NoMercy.Database.Queries.People;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>A titled row of cards on the page of one title or person, left out while it holds none.</summary>
public static class CardRows
{
    /// <summary>A known row: the kit gives it its title, and an empty row is left out by its definition.</summary>
    public static NMCarousel From(RowKind kind, IEnumerable<PageCard> cards) =>
        NMCarousel.From(kind, cards.Select(KitCards.Card));

    /// <summary>A known row of people: the cast or the crew.</summary>
    public static NMCarousel People(RowKind kind, IEnumerable<PersonRow> people) =>
        From(kind, people.Select(PageCard.From));

    public static NMCarousel? From(Text title, IEnumerable<PageCard> cards)
    {
        List<NMCard> items = [.. cards.Select(KitCards.Card)];

        return items.Count switch
        {
            0 => null,
            _ => NMCarousel.From(title, items).WithPlace(CarouselPlace.Page),
        };
    }
}
