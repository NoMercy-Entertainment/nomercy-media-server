// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Imports;

public static class TitleIdentificationQueries
{
    public static Task<bool> HasShowAsync(MediaContext context, int id) =>
        ShowById(context, id).AnyAsync();

    public static Task<string?> FindShowTitleAsync(MediaContext context, int id) =>
        ShowById(context, id).Select(show => show.Title).FirstOrDefaultAsync();

    public static Task<Tv?> FindShowAsync(MediaContext context, int id) =>
        ShowById(context, id).FirstOrDefaultAsync();

    public static Movie? FindMovie(MediaContext context, int id) =>
        context.Movies.AsNoTracking().FirstOrDefault(movie => movie.Id == id);

    public static Task<Season?> FindSeasonAsync(MediaContext context, int showId, int number) =>
        context
            .Seasons.AsNoTracking()
            .FirstOrDefaultAsync(season => season.TvId == showId && season.SeasonNumber == number);

    public static Episode? FindEpisode(MediaContext context, int showId, int season, int? number) =>
        NumberedEpisode(context, showId, season, number).FirstOrDefault();

    public static Task<Episode?> FindEpisodeAsync(
        MediaContext context,
        int showId,
        int season,
        int number
    ) => NumberedEpisode(context, showId, season, number).FirstOrDefaultAsync();

    public static Task<Episode?> FindAiredEpisodeAsync(
        MediaContext context,
        int showId,
        DateOnly date
    ) =>
        InEpisodeOrder(
                context
                    .Episodes.AsNoTracking()
                    .Where(episode =>
                        episode.TvId == showId
                        && episode.AirDate.HasValue
                        && episode.AirDate.Value.Year == date.Year
                        && episode.AirDate.Value.Month == date.Month
                        && episode.AirDate.Value.Day == date.Day
                    )
            )
            .FirstOrDefaultAsync();

    public static List<Episode> ListNumberedEpisodes(MediaContext context, int showId) =>
        [
            .. InEpisodeOrder(
                context.Episodes.Where(episode =>
                    episode.TvId == showId && episode.SeasonNumber > 0
                )
            ),
        ];

    private static IQueryable<Tv> ShowById(MediaContext context, int id) =>
        context.Tvs.AsNoTracking().Where(show => show.Id == id);

    private static IQueryable<Episode> NumberedEpisode(
        MediaContext context,
        int showId,
        int season,
        int? number
    ) =>
        context
            .Episodes.AsNoTracking()
            .Where(episode =>
                episode.TvId == showId
                && episode.SeasonNumber == season
                && episode.EpisodeNumber == number
            );

    private static IOrderedQueryable<Episode> InEpisodeOrder(IQueryable<Episode> rows) =>
        rows.OrderBy(episode => episode.SeasonNumber).ThenBy(episode => episode.EpisodeNumber);
}
