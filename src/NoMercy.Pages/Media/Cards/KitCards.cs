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

using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Rune;
using PaletteColors = NoMercy.Kit.PaletteColors;
using StoredColorPalette = NoMercy.Database.ColorPalette;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The kit views every Rune page of the server builds from the same card data.</summary>
public static class KitCards
{
    public static NMCard Card(PageCard data)
    {
        NMCard card = new NMCard()
            .WithShows(data.Shows)
            .WithTitle(data.Title)
            .WithKind(data.Kind)
            .WithLink(data.Link);

        if (data.TitleSort.Length > 0)
            card = card.WithTitleSort(data.TitleSort);
        if (data.Poster is not null)
            card = card.WithPoster(data.Poster);
        if (data.Backdrop is not null)
            card = card.WithBackdrop(data.Backdrop);
        if (data.Logo is not null)
            card = card.WithLogo(data.Logo);
        if (data.ColorPalette is not null)
            card = card.WithColorPalette(KitPalette.Of(data.ColorPalette));
        if (data.HaveItems is { } have)
            card = card.WithHaveItems(have);
        if (data.NumberOfItems is { } number)
            card = card.WithNumberOfItems(number);
        if (data.Subtitle is not null)
            card = card.WithSubtitle(data.Subtitle);
        if (!string.IsNullOrEmpty(data.Overview))
            card = card.WithOverview(data.Overview);
        if (data.HasDied)
            card = card.WithHasDied();

        return card;
    }

    // The kit draws a card of this kind as one picture that opens in the app's viewer.
    private const string PictureKind = "image";

    public static NMCard Poster(TitlePicture picture) =>
        Picture(picture)
            .WithPoster(picture.FilePath)
            .WithColorPalette(new() { Poster = ColorsOf(picture) });

    public static NMCard Backdrop(TitlePicture picture) =>
        Picture(picture)
            .WithBackdrop(picture.FilePath)
            .WithColorPalette(new() { Backdrop = ColorsOf(picture) });

    private static NMCard Picture(TitlePicture picture) =>
        new NMCard()
            .WithShows(Shown.As(PictureKind, picture.FilePath.TrimStart('/')))
            .WithKind(PictureKind);

    private static PaletteColors? ColorsOf(TitlePicture picture) =>
        KitPalette.Of(StoredColorPalette.FromJsonOrNull(picture.ColorPalette)?.Image);

    /// <summary>The kit's group card. A season names itself by a key with its year; any other name is data.</summary>
    public static NMGroupCard GroupCard(PageGroup data)
    {
        NMGroupCard card = new NMGroupCard()
            .WithShows(Shown.As(data.Kind, data.Id))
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

    /// <summary>The hero on a group: it goes through the wide pictures of the posters the card shows in front.</summary>
    public static NMHero Hero(PageGroup group)
    {
        string[] slides =
        [
            .. group.ItemPosters.Select(poster => poster.Backdrop).OfType<string>().Distinct(),
        ];

        // A season is named by a key, which the hero cannot say: the card in focus names it.
        string name = group.Year switch
        {
            null => group.Title,
            _ => string.Empty,
        };

        return new NMHero()
            .WithTitle(name)
            .WithBackdrop(slides.FirstOrDefault() ?? string.Empty)
            .WithSlides([.. slides.Take(HeroSlides)])
            .WithBandColor(group.AccentColor);
    }

    // As many as the card shows in front.
    private const int HeroSlides = 3;

    public static Text GroupTitle(PageGroup data)
    {
        if (data.Year is not { } year)
            return Words.Verbatim(data.Title);

        object values = new { year };
        return data.Season switch
        {
            "winter" => new Text(Winter, values),
            "spring" => new Text(Spring, values),
            "summer" => new Text(Summer, values),
            "fall" => new Text(Fall, values),
            _ => Words.Verbatim(data.Title),
        };
    }

    /// <summary>The second line of a group card: how many titles of the group the library holds.</summary>
    public const string GroupItems = "library.base.item_count";
    public const string OneItem = "library.base.one_item";

    /// <summary>A count of titles in words: "1 item", "7 items".</summary>
    public static Text CountOf(int count) =>
        count switch
        {
            1 => new Text(OneItem, new { count }),
            _ => new Text(GroupItems, new { count }),
        };

    public const string Winter = "library.season.winter";
    public const string Spring = "library.season.spring";
    public const string Summer = "library.season.summer";
    public const string Fall = "library.season.fall";

    public static NMHomeCard HomeCard(HeroCard hero)
    {
        NMHomeCard card = new NMHomeCard()
            .WithShows(hero.Shows)
            .WithTitle(hero.Title)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithPoster(hero.Poster ?? string.Empty)
            .WithPosterIsTextless(hero.PosterIsTextless)
            .WithLogo(hero.Logo ?? string.Empty)
            .WithLink(hero.Link);

        return hero.ColorPalette switch
        {
            null => card,
            { } palette => card.WithColorPalette(KitPalette.Of(palette)),
        };
    }

    /// <summary>The hero of a TV page on the title it starts on; the kit view follows the focus after that.</summary>
    public static NMHero Hero(HeroCard hero)
    {
        NMHero view = new NMHero()
            .WithTitle(hero.Title)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithLogo(hero.Logo ?? string.Empty);

        return hero.ColorPalette switch
        {
            null => view,
            { } palette => view.WithColorPalette(KitPalette.Of(palette)),
        };
    }
}
