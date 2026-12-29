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

using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>A genre, and a playlist without a cover of its own: the kit's group card with the covers of the albums inside.</summary>
public static class MusicGroupCards
{
    private const string SquareShape = "square";

    /// <summary>The card of any music row: the group card where the row has no picture of its own.</summary>
    [Words(KitCards.GroupItems, KitCards.OneItem)]
    public static IComponent CardOf(MusicCardRow row) =>
        row.ShowsAlbums switch
        {
            true => Card(row),
            false => MusicStartPageController.Card(row),
        };

    /// <summary>The same card on one screen: today's TV names a genre without its number of tracks.</summary>
    public static IComponent CardOn(MusicCardRow row, Screen screen) =>
        (row.ShowsAlbums, screen) switch
        {
            (true, Screen.Tv or Screen.Cast) => Named(row),
            _ => CardOf(row),
        };

    public static NMGroupCard Card(MusicCardRow row) =>
        Named(row).WithSubtitle(KitCards.CountOf(row.TrackCount));

    private static NMGroupCard Named(MusicCardRow row)
    {
        ItemPoster[] covers = CoversOf(row);
        string name = NameOf(row);

        return new NMGroupCard()
            .WithShows(MusicStartPageController.ShownBy(row))
            .WithKind(MusicStartPageController.KindOf(row))
            .WithTitle(NoMercy.Rune.Words.Verbatim(name))
            .WithLink(row.Link)
            .WithIcon(GroupCardIcons.For(name))
            .WithAccentColor(PageGroup.AccentOf(covers))
            .WithItemShape(SquareShape)
            .WithItemPosters(covers)
            .WithHaveItems(row.TrackCount)
            .WithNumberOfItems(row.TrackCount);
    }

    /// <summary>The hero on a group: it goes through the covers the card shows in front.</summary>
    public static NMHero Hero(MusicCardRow row)
    {
        ItemPoster[] covers = [.. CoversOf(row).Take(GroupItemPosters.FrontPosters)];
        NMHero hero = new NMHero()
            .WithTitle(NameOf(row))
            .WithBackdrop(covers.FirstOrDefault()?.Src ?? string.Empty)
            .WithBackdropIsCover()
            .WithSlides([.. covers.Select(cover => cover.Src)])
            .WithBandColor(PageGroup.AccentOf(covers));

        return covers
            .Select(cover => cover.ColorPalette)
            .FirstOrDefault(found => found is not null) switch
        {
            null => hero,
            { } colors => hero.WithColorPalette(new() { Poster = colors }),
        };
    }

    // A genre is stored in lower case; a playlist keeps the name its owner gave it.
    private static string NameOf(MusicCardRow row) =>
        row.Kind switch
        {
            MusicKind.Genre => row.Name.ToTitleCase(),
            _ => row.Name,
        };

    private static ItemPoster[] CoversOf(MusicCardRow row) =>
        [
            .. row.Covers.Select(cover => new ItemPoster
            {
                Src = MusicStartPageController.Served(cover.Src) ?? cover.Src,
                Url = MusicStartPageController.Served(cover.Src),
                Color = cover.Color,
                ColorPalette = KitPalette.Of(cover.ColorPalette),
            }),
        ];
}
