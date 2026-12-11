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
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The kit views every Rune page of the server builds from the same card data.</summary>
public static class KitCards
{
    public static NMCard Card(PageCard data)
    {
        NMCard card = new NMCard().WithTitle(data.Title).WithKind(data.Kind).WithLink(data.Link);

        if (data.Poster is not null)
            card = card.WithPoster(data.Poster);
        if (data.Backdrop is not null)
            card = card.WithBackdrop(data.Backdrop);
        if (data.Logo is not null)
            card = card.WithLogo(data.Logo);
        if (data.ColorPalette is not null)
            card = card.WithColorPalette(data.ColorPalette);
        if (data.HaveItems is { } have)
            card = card.WithHaveItems(have);
        if (data.NumberOfItems is { } number)
            card = card.WithNumberOfItems(number);
        if (data.Subtitle is not null)
            card = card.WithSubtitle(data.Subtitle);
        if (!string.IsNullOrEmpty(data.Overview))
            card = card.WithOverview(data.Overview);

        return card;
    }

    /// <summary>The kit's group card. A season names itself by a key with its year; any other name is data.</summary>
    public static NMGroupCard GroupCard(PageGroup data)
    {
        NMGroupCard card = new NMGroupCard()
            .WithTitle(GroupTitle(data))
            .WithSubtitle(new Text(GroupItems, new { count = data.HaveItems }))
            .WithLink(data.Link)
            .WithKind(data.Kind)
            .WithIcon(data.Icon)
            .WithAccentColor(data.AccentColor)
            .WithItemShape(data.ItemShape)
            .WithItemPosters(data.ItemPosters)
            .WithHaveItems(data.HaveItems)
            .WithNumberOfItems(data.NumberOfItems);

        return string.IsNullOrEmpty(data.Overview) switch
        {
            true => card,
            false => card.WithOverview(data.Overview),
        };
    }

    private static Text GroupTitle(PageGroup data)
    {
        if (
            data.Year is { } year
            && SeasonWords.TryGetValue($"group.season.{data.Season}", out string? season)
        )
            return new(season, new Dictionary<string, object> { ["year"] = year });

        return Words.Verbatim(data.Title);
    }

    /// <summary>The second line of a group card: how many titles of the group the library holds.</summary>
    public const string GroupItems = "{count} items";

    /// <summary>The name of an anime season by the key today's group card sends; the English text is the Rune key.</summary>
    public static readonly IReadOnlyDictionary<string, string> SeasonWords = new Dictionary<
        string,
        string
    >
    {
        ["group.season.winter"] = Winter,
        ["group.season.spring"] = Spring,
        ["group.season.summer"] = Summer,
        ["group.season.fall"] = Fall,
    };

    public const string Winter = "Winter {year}";
    public const string Spring = "Spring {year}";
    public const string Summer = "Summer {year}";
    public const string Fall = "Fall {year}";

    public static NMHomeCard HomeCard(HeroCard hero) =>
        new NMHomeCard()
            .WithTitle(hero.Title)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithPoster(hero.Poster ?? string.Empty)
            .WithPosterIsTextless(hero.PosterIsTextless)
            .WithLogo(hero.Logo ?? string.Empty)
            .WithColorPalette(hero.ColorPalette)
            .WithLink(hero.Link);

    /// <summary>The hero of a TV page on the title it starts on; the kit view follows the focus after that.</summary>
    public static NMHero Hero(HeroCard hero) =>
        new NMHero()
            .WithTitle(hero.Title)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithLogo(hero.Logo ?? string.Empty)
            .WithColorPalette(hero.ColorPalette);
}
