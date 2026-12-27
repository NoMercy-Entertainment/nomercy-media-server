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

using NoMercy.Database;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using KitColorPalette = NoMercy.Kit.ColorPalette;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The seasons of a show in one picker: each season is a row of its episodes.</summary>
public static class SeasonPicker
{
    public const string NextTitle = "common.next";
    public const string AnnouncedTitle = "info.to_be_announced";
    public const string UnnamedTitle = "info.unnamed_season";

    private const int FirstSeason = 1;

    /// <summary>A TV lists only what plays of a held show; every other list has all seasons and episodes.</summary>
    public static NMRowPicker? From(
        ShowSeasons show,
        Screen screen,
        int rolloverPercent,
        DateTime now,
        ViewerTexts texts
    )
    {
        string announced = texts.Of(AnnouncedTitle);
        bool listsAll = screen != Screen.Tv || !show.IsHeld;
        ILookup<int, EpisodeRow> episodes = show
            .Episodes.Where(episode => episode.Available || listsAll)
            .ToLookup(episode => episode.SeasonNumber);
        List<SeasonRow> seasons =
        [
            .. show.Seasons.Where(season => listsAll || episodes.Contains(season.SeasonNumber)),
        ];

        return seasons.Count switch
        {
            0 => null,
            _ => new NMRowPicker()
                .WithSelected(OpenSeason(seasons, show.NextUp))
                .WithLatest(LatestSeason(seasons, episodes, now))
                .WithRows(
                    seasons.Select(season =>
                        Row(
                            season,
                            episodes[season.SeasonNumber]
                                .Select(episode => Card(episode, show.NextUp, rolloverPercent))
                                .DefaultIfEmpty(Announced(season, announced, screen))
                        )
                    )
                ),
        };
    }

    // The season the viewer is in, else season 1, else the first.
    private static int OpenSeason(List<SeasonRow> seasons, ContinueTarget? nextUp)
    {
        int next = seasons.FindIndex(season => season.SeasonNumber == nextUp?.Season);
        int first = seasons.FindIndex(season => season.SeasonNumber == FirstSeason);

        return next switch
        {
            >= 0 => next,
            _ => Math.Max(first, 0),
        };
    }

    // The highest season that has aired; the specials and an announced season count only when there is nothing else.
    private static int LatestSeason(
        List<SeasonRow> seasons,
        ILookup<int, EpisodeRow> episodes,
        DateTime now
    )
    {
        SeasonRow latest = seasons
            .OrderByDescending(season => season.SeasonNumber > 0)
            .ThenByDescending(season =>
                episodes[season.SeasonNumber]
                    .Any(episode => episode.Available || episode.AirDate <= now)
            )
            .ThenByDescending(season => season.SeasonNumber)
            .First();

        return seasons.IndexOf(latest);
    }

    // The row has an id of its own, so a pick stays on its season when the list changes.
    private static NMCarousel Row(SeasonRow season, IEnumerable<NMEpisodeCard> episodes) =>
        new NMCarousel()
            .WithId($"season-{season.SeasonNumber}")
            .WithTitle(TitleOf(season))
            .WithItems(episodes);

    private static Text TitleOf(SeasonRow season) =>
        season.Title switch
        {
            null => new Text(UnnamedTitle, new { number = season.SeasonNumber }),
            { } name => Words.Verbatim($"{season.SeasonNumber} - {name}"),
        };

    // Today's phone app says only that the season is announced: no picture and no date.
    private static NMEpisodeCard Announced(SeasonRow season, string name, Screen screen)
    {
        NMEpisodeCard card = new NMEpisodeCard().WithName(name).WithUnavailable();

        return screen switch
        {
            Screen.Phone or Screen.Tablet => card,
            _ => EpisodeCards.WithPicture(
                card,
                season.Backdrop,
                BackdropColors(season.ColorPalette),
                season.AirDate
            ),
        };
    }

    // The backdrop is drawn as the still of the card, so its colors go in that place too.
    private static KitColorPalette? BackdropColors(string? stored) =>
        ColorPalette.FromJsonOrNull(stored)?.Backdrop switch
        {
            { } backdrop => new() { Still = KitPalette.Of(backdrop) },
            null => null,
        };

    private static NMEpisodeCard Card(
        EpisodeRow episode,
        ContinueTarget? nextUp,
        int rolloverPercent
    )
    {
        NMEpisodeCard card = EpisodeCards.From(episode, rolloverPercent);
        bool isNext =
            nextUp?.Season == episode.SeasonNumber && nextUp.Episode == episode.EpisodeNumber;

        return isNext switch
        {
            true => card.WithMark(NextTitle),
            false => card,
        };
    }
}
