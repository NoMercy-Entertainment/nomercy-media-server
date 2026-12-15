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

namespace NoMercy.Pages.Media.Cards;

/// <summary>The parts an info page shares: the head with its two buttons, and the cast and crew rows.</summary>
public static class TitleHead
{
    public static NMHomeCard From(PageCard card, bool liked, bool onWatchList)
    {
        Uri link = new(card.Link, UriKind.Relative);

        return KitCards
            .HomeCard(HeroCard.From(card))
            .WithActions(TitleActions.Like(link, liked), TitleActions.WatchList(link, onWatchList));
    }

    public static NMCarousel Cast(IEnumerable<PersonRow> people) =>
        CardRows.From(RowKind.Cast, people.Select(PageCard.From));

    public static NMCarousel Crew(IEnumerable<PersonRow> people) =>
        CardRows.From(RowKind.Crew, people.Select(PageCard.From));
}
