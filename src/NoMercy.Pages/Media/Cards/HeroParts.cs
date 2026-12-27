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
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>What the hero of a movie, a show, a collection and a special have in common.</summary>
public static class HeroParts
{
    /// <summary>A hero with the pictures and the name of the title, before its buttons and facts.</summary>
    public static NMInfoHero Pictured(PageCard card, string? backdrop) =>
        new NMInfoHero()
            .WithBackdrop(NMBackdrop.From(backdrop))
            .WithLogo(NMLogo.From(card.Logo))
            .WithPoster(KitCards.Card(AsPoster(card)))
            .WithTitle(NMTitle.From(card.Title));

    // The poster alone: the facts carry the have-of-total count, and the title is beside it.
    private static PageCard AsPoster(PageCard card) =>
        card with
        {
            HaveItems = null,
            NumberOfItems = null,
            Title = string.Empty,
        };

    public static Tag ToTag(this HeadTag tag) =>
        new(tag.Id.ToString(CultureInfo.InvariantCulture), tag.Name, tag.Image);

    /// <summary>A genre that opens its own page, as a press on it does in today's phone app.</summary>
    public static Tag ToGenreLink(this HeadTag genre) =>
        genre.ToTag() with
        {
            Link = $"/genres/{genre.Id}",
        };

    /// <summary>The watch list button of a TV, which shows its words: they name what a press does now.</summary>
    [Words(TitleActions.RemoveWatchListTitle)]
    public static UiAction TvWatchList(Uri link, bool isOnList)
    {
        UiAction watchList = TitleActions.WatchList(link, isOnList);

        return isOnList switch
        {
            true => watchList.WithTitle(TitleActions.RemoveWatchListTitle),
            false => watchList,
        };
    }

    /// <summary>
    /// The desktop row stays short: the watch list, <paramref name="lists"/> and what a manager does stand
    /// in one menu. Today's phone head has only the watch list button.
    /// </summary>
    public static UiAction[] ListButtons(
        Screen screen,
        Uri link,
        bool isOnList,
        UiAction[] lists,
        UiAction[] managerItems
    ) =>
        screen switch
        {
            Screen.Desktop =>
            [
                TitleActions.More([
                    TitleActions.WatchListItem(link, isOnList),
                    .. lists,
                    .. managerItems,
                ]),
            ],
            _ => [TitleActions.WatchList(link, isOnList)],
        };
}
