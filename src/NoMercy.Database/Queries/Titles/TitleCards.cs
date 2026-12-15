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

using System.Linq.Expressions;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The one card of a movie or show: translated words when there are any, the best English logo.</summary>
internal static class TitleCards
{
    public static Expression<Func<TitleSource, TitleCardRow>> Card(string? language) =>
        ArtRules.WithCardLogo(Words(language), title => title.Images);

    /// <summary>The card of a title with its words as stored, as continue watching draws it.</summary>
    public static Expression<Func<TitleSource, TitleCardRow>> PlainCard =>
        ArtRules.WithCardLogo(Words(null).Untranslated(), title => title.Images);

    /// <summary>The card of a collection on the overview: its title in the language, else English, else as stored.</summary>
    public static Expression<Func<TitleSource, TitleCardRow>> FallbackCard(string? language) =>
        ArtRules.WithCardLogo(
            Words(language).WithTitle(FallbackTitle(language)),
            title => title.Images
        );

    // Any translation in the language wins, even an empty one, as the overview cards always read it.
    private static Expression<Func<TitleSource, string>> FallbackTitle(string? language) =>
        title =>
            title
                .Translations.Where(t => t.Iso6391 == language)
                .Select(t => t.Title)
                .FirstOrDefault()
            ?? title
                .Translations.Where(t => t.Iso6391 == ArtRules.FallbackLanguage)
                .Select(t => t.Title)
                .FirstOrDefault()
            ?? title.Title;

    private static Expression<Func<TitleSource, TitleCardRow>> Words(string? language) =>
        title => new TitleCardRow
        {
            Kind = title.Kind,
            Id = title.Id,
            Title = title
                .Translations.Where(t => t.Iso6391 == language && !string.IsNullOrEmpty(t.Title))
                .Select(t => t.Title)
                .FirstOrDefault()
                ?? title.Title,
            TitleSort = title.TitleSort,
            Overview = title
                .Translations.Where(t => t.Iso6391 == language && !string.IsNullOrEmpty(t.Overview))
                .Select(t => t.Overview)
                .FirstOrDefault()
                ?? title.Overview,
            Poster = title.Poster,
            Backdrop = title.Backdrop,
            ColorPalette = title.Palette,
            HaveItems = title.HaveItems,
            NumberOfItems = title.NumberOfItems,
        };

    public static IQueryable<TitleCardRow> AsCardRow(
        this IQueryable<TitleSource> titles,
        string? language
    ) => titles.Select(Card(language));

    public static IQueryable<TitleCardRow> AsFallbackCardRow(
        this IQueryable<TitleSource> titles,
        string? language
    ) => titles.Select(FallbackCard(language));

    public static IQueryable<TitleCardRow> AsPlacedCardRow(
        this IQueryable<TitleSource> titles,
        string? language
    ) => titles.Select(Card(language).Placed());
}
