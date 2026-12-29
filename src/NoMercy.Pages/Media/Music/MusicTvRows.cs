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

using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>A music list on a TV and a cast screen: rows named "Artists: A" under a hero on the first card.</summary>
public static class MusicTvRows
{
    // The names that start with no letter; their row stands last.
    private const string Rest = "#";

    /// <summary>One row per letter of the name, or the one row of <paramref name="letter"/>.</summary>
    public static IEnumerable<NMCarousel> Of(
        string kind,
        Func<string, Text> titleOf,
        string? letter,
        IReadOnlyCollection<MusicCardRow> cards
    ) =>
        Groups(letter, cards)
            .Select(group =>
                TvRows.Row(
                    $"{kind}-{group.Key.ToLowerInvariant()}",
                    titleOf(group.Key),
                    group.Select(row => MusicGroupCards.CardOn(row, Screen.Tv))
                )
            );

    public static NMHero? HeroOf(string? letter, IReadOnlyCollection<MusicCardRow> cards) =>
        Groups(letter, cards).SelectMany(group => group).Select(Hero).FirstOrDefault();

    private static IEnumerable<IGrouping<string, MusicCardRow>> Groups(
        string? letter,
        IReadOnlyCollection<MusicCardRow> cards
    ) =>
        cards
            .GroupBy(card =>
                letter switch
                {
                    null => AlphaBucket.LetterFor(card.Name),
                    "_" => Rest,
                    _ => letter.ToUpperInvariant(),
                }
            )
            .OrderBy(group => group.Key == Rest)
            .ThenBy(group => group.Key, StringComparer.Ordinal);

    private static NMHero Hero(MusicCardRow row)
    {
        if (row.ShowsAlbums)
            return MusicGroupCards.Hero(row);

        NMHero hero = new NMHero()
            .WithTitle(row.Name)
            .WithBackdrop(MusicStartPageController.Served(row.Cover) ?? string.Empty)
            .WithBackdropIsCover();

        if (MusicStartPageController.BylineOf(row) is { } byline)
            hero = hero.WithByline(byline);
        if (MusicStartPageController.ColorOf(row) is { } color)
            hero = hero.WithBandColor(color);
        // The page takes its color from the poster side of a palette.
        if (KitPalette.OfStored(row.ColorPalette)?.Cover is { } colors)
            hero = hero.WithColorPalette(new() { Poster = colors });

        return hero;
    }
}
