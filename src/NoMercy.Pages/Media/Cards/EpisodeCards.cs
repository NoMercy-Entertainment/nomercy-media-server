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

using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;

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
            .WithWatched(row.Progress * Percent > rolloverPercent)
            .WithLink(
                $"/tv/{row.TvId}/watch?season={row.SeasonNumber}&episode={row.EpisodeNumber}"
            );

        return WithOptional(card, row);
    }

    private static NMEpisodeCard WithOptional(NMEpisodeCard card, EpisodeRow row)
    {
        if (row.Still is not null)
            card = card.WithStill(row.Still);
        if (row.AirDate is { } airDate)
            card = card.WithAirDate(airDate.ToString("yyyy-MM-dd"));

        return card;
    }
}
