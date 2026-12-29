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
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>A list page on a TV and a cast screen: rows of cards under a hero, where the other screens draw one grid.</summary>
public static class TvRows
{
    /// <summary>One row per first letter of the sort title; a letter without a title has no row.</summary>
    public static IEnumerable<NMCarousel> ByLetter(IEnumerable<PageCard> cards) =>
        Under(
            AlphaBucket.Buckets,
            cards,
            card => LetterOf(card.TitleSort, card.Title),
            KitCards.Card
        );

    /// <summary>The row of a title: a special may be stored without a sort title, then its name decides.</summary>
    public static string LetterOf(string? sortTitle, string? title) =>
        AlphaBucket.LetterFor(
            string.IsNullOrWhiteSpace(sortTitle) switch
            {
                true => title,
                false => sortTitle,
            }
        );

    /// <summary>One row per key, in the order of the keys; a key without a card has no row.</summary>
    public static IEnumerable<NMCarousel> Under<T>(
        IEnumerable<string> keys,
        IEnumerable<T> cards,
        Func<T, string> keyOf,
        Func<T, IComponent?> draw
    )
    {
        ILookup<string, T> held = cards.ToLookup(keyOf);

        return keys.Where(held.Contains)
            .Select(key => Row(key, NoMercy.Rune.Words.Verbatim(key), held[key].Select(draw)));
    }

    public static NMCarousel Row(string id, Text title, IEnumerable<IComponent?> cards) =>
        new NMCarousel().WithId(id).WithTitle(title).WithItems(cards);

    /// <summary>The hero on the first title; the kit view follows the focus after that.</summary>
    public static NMHero? HeroOf(IEnumerable<PageCard> cards) =>
        cards.FirstOrDefault() switch
        {
            null => null,
            { } first => KitCards.Hero(HeroCard.From(first)),
        };
}
