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
using NoMercy.Database.Queries.TvShows;
using NoMercy.Providers.TMDB.Models.Episode;
using NoMercy.Providers.TMDB.Models.Season;

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>Turns a season of TMDB into the rows a held season has.</summary>
internal static class RemoteSeason
{
    public static SeasonRow RowOf(TmdbSeasonDetails season) =>
        string.IsNullOrEmpty(season.Name) switch
        {
            true => new(season.SeasonNumber, Title: null),
            false => new(season.SeasonNumber, season.Name),
        };

    public static IEnumerable<EpisodeRow> EpisodesOf(int showId, TmdbSeasonDetails season) =>
        season
            .Episodes.OrderBy(episode => episode.EpisodeNumber)
            .Select(episode => EpisodeOf(showId, season.SeasonNumber, episode));

    private static EpisodeRow EpisodeOf(int showId, int season, TmdbEpisode episode) =>
        new()
        {
            Id = episode.Id,
            TvId = showId,
            SeasonNumber = season,
            EpisodeNumber = episode.EpisodeNumber,
            Title = episode.Name ?? string.Empty,
            Overview = episode.Overview,
            Still = episode.StillPath,
            AirDate = episode.AirDate,
        };
}
