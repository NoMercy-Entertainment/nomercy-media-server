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
    /// <param name="posterLink">What a press on the poster opens; the title itself when it is not given</param>
    public static NMInfoHero Pictured(PageCard card, string? backdrop, string? posterLink = null) =>
        new NMInfoHero()
            .WithBackdrop(NMBackdrop.From(backdrop))
            .WithLogo(NMLogo.From(card.Logo))
            .WithPoster(Poster(card, posterLink ?? card.Link))
            .WithTitle(NMTitle.From(card.Title));

    // The poster draws no words, so a link that plays says so to a screen reader, as today.
    [Words(PlayLabel)]
    private static NMCard Poster(PageCard card, string link)
    {
        NMCard poster = KitCards.Card(AsPoster(card) with { Link = link });

        return (link == WatchLink(card)) switch
        {
            true => poster.WithA11yLabel(PlayLabel),
            false => poster,
        };
    }

    private const string PlayLabel = "common.play";

    private static string WatchLink(PageCard card) => $"{card.Link}/watch";

    /// <summary>The poster of the desktop page plays the title, and opens nothing when there is no file.</summary>
    public static string PosterLink(Screen screen, PageCard card, bool plays) =>
        (screen, plays) switch
        {
            (Screen.Desktop, true) => WatchLink(card),
            (Screen.Desktop, false) => string.Empty,
            _ => card.Link,
        };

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

    /// <summary>A company or a network, which opens its own site when it has one.</summary>
    public static Tag ToSiteLink(this HeadTag tag) =>
        tag.ToTag() with
        {
            Link = tag.Homepage?.OriginalString,
        };

    /// <summary>A genre, which opens its own page.</summary>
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
