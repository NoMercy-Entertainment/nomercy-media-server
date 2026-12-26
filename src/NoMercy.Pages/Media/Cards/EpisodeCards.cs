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
using NoMercy.Database;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using KitColorPalette = NoMercy.Kit.ColorPalette;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The episode cards of a show's page, each opening the episode as today's seasons row does.</summary>
public static class EpisodeCards
{
    private const string EpisodeKind = "episode";
    private const string SpecialKind = "special";
    private const double Percent = 100;

    /// <summary>An episode counts as watched past the rollover percent of the watch page.</summary>
    public static NMEpisodeCard From(EpisodeRow row, int rolloverPercent)
    {
        NMEpisodeCard card = new NMEpisodeCard()
            .WithShows(Shown.As(EpisodeKind, row.Id))
            .WithEpisodeId(row.Id.ToString())
            .WithKind(
                row.SeasonNumber switch
                {
                    0 => SpecialKind,
                    _ => EpisodeKind,
                }
            )
            .WithSeason(row.SeasonNumber)
            .WithEpisode(row.EpisodeNumber)
            .WithName(row.Title)
            .WithDuration(row.DurationSeconds)
            .WithProgress(row.Progress)
            .WithWatched(row.Progress * Percent > rolloverPercent);

        return WithPicture(
            WithPlay(card, row),
            row.Still,
            ColorPalette.FromJsonOrNull(row.ColorPalette) switch
            {
                { } palette => KitPalette.Of(palette),
                null => null,
            },
            row.AirDate
        );
    }

    /// <summary>The picture, its colors and the air date, each only when there is one.</summary>
    internal static NMEpisodeCard WithPicture(
        NMEpisodeCard card,
        string? still,
        KitColorPalette? palette,
        DateTime? airDate
    )
    {
        if (still is not null)
            card = card.WithStill(still);
        if (palette is not null)
            card = card.WithColorPalette(palette);
        if (airDate is { } day)
            card = card.WithAirDate(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        return card;
    }

    // An episode without a file opens nothing.
    private static NMEpisodeCard WithPlay(NMEpisodeCard card, EpisodeRow row) =>
        row.Available switch
        {
            true => card.WithLink(
                $"/tv/{row.TvId}/watch?season={row.SeasonNumber}&episode={row.EpisodeNumber}"
            ),
            false => card.WithUnavailable(),
        };
}
