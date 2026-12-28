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

using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The bar with "#" and A to Z beside a page: every letter, the ones with nothing under them dim.</summary>
public static class LetterIndexes
{
    // Today's routes name the "#" letter "_": a "#" cannot be part of a path.
    private const string Rest = "#";
    private const string RestRoute = "_";

    // Today a phone and a tablet hide the bar while this many letters or fewer have a card (Indexer.kt).
    private const int ShortList = 10;

    /// <summary>A phone gets a short bar too: its kit hides it and keeps the room at the edge of the cards, as today.</summary>
    public static bool IsLeftOut(Screen screen, IReadOnlyCollection<string> held) =>
        screen == Screen.Tablet && held.Count <= ShortList;

    /// <summary>A page with no page per letter: a press jumps to the card, the link names the page.</summary>
    public static NMLetterIndex OnPage(string page, IReadOnlyCollection<string> held) =>
        new NMLetterIndex().WithLetters(
            AlphaBucket
                .Buckets.Select(letter => new LetterEntry
                {
                    Letter = letter,
                    Link = page,
                    Enabled = held.Contains(letter),
                })
                .ToList()
        );

    /// <summary>The letter a card files under today: the first letter or digit of its sort title.</summary>
    public static string LetterOf(string? sortTitle, string title)
    {
        string name = string.IsNullOrWhiteSpace(sortTitle) switch
        {
            true => title,
            false => sortTitle,
        };

        return AlphaBucket.LetterFor(
            string.Concat(name.SkipWhile(sign => !char.IsLetterOrDigit(sign)))
        );
    }

    /// <summary>The bar whose letters open <c>{page}/letter/{letter}</c>.</summary>
    public static NMLetterIndex Of(string page, IReadOnlyCollection<string> held) =>
        new NMLetterIndex().WithLetters(
            AlphaBucket
                .Buckets.Select(letter => new LetterEntry
                {
                    Letter = letter,
                    Link = $"{page}/letter/{RouteOf(letter)}",
                    Enabled = held.Contains(letter),
                })
                .ToList()
        );

    /// <summary>The bar of a page that shows one letter; <paramref name="open"/> is that letter as its route names it.</summary>
    public static NMLetterIndex Of(string page, IReadOnlyCollection<string> held, string open) =>
        Of(page, held)
            .WithActive(
                open switch
                {
                    RestRoute => Rest,
                    _ => open.ToUpperInvariant(),
                }
            );

    private static string RouteOf(string letter) =>
        letter switch
        {
            Rest => RestRoute,
            _ => letter,
        };
}
