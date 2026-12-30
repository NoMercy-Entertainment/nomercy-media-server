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

namespace NoMercy.Database.Queries.Specials;

public static class SpecialSeedEdits
{
    public static Task StoreAsync(MediaContext context, Special special) =>
        context
            .Specials.Upsert(special)
            .On(row => new { row.Id })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        Title = incoming.Title,
                        Backdrop = incoming.Backdrop,
                        Poster = incoming.Poster,
                        Logo = incoming.Logo,
                        Overview = incoming.Overview,
                        Creator = incoming.Creator,
                        _colorPalette = incoming._colorPalette,
                    }
            )
            .RunAsync();

    public static bool HasMovie(MediaContext context, int movieId) =>
        context.Movies.Any(movie => movie.Id == movieId);

    public static Task<bool> HasShowAsync(MediaContext context, int showId) =>
        context.Tvs.AnyAsync(show => show.Id == showId);

    public static Task<int[]> ListEpisodeNumbersAsync(
        MediaContext context,
        int showId,
        int season
    ) =>
        context
            .Episodes.Where(episode => episode.TvId == showId && episode.SeasonNumber == season)
            .Select(episode => episode.EpisodeNumber)
            .ToArrayAsync();

    public static Task<Episode?> FindTrackedEpisodeAsync(
        MediaContext context,
        int showId,
        int season,
        int number
    ) =>
        context.Episodes.FirstOrDefaultAsync(episode =>
            episode.TvId == showId
            && episode.SeasonNumber == season
            && episode.EpisodeNumber == number
        );

    public static Task StoreMovieItemAsync(MediaContext context, SpecialItem item) =>
        context
            .SpecialItems.Upsert(item)
            .On(row => new { row.SpecialId, row.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        SpecialId = incoming.SpecialId,
                        MovieId = incoming.MovieId,
                        Order = incoming.Order,
                    }
            )
            .RunAsync();

    public static Task StoreEpisodeItemAsync(MediaContext context, SpecialItem item) =>
        context
            .SpecialItems.Upsert(item)
            .On(row => new { row.SpecialId, row.EpisodeId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        SpecialId = incoming.SpecialId,
                        EpisodeId = incoming.EpisodeId,
                        Order = incoming.Order,
                    }
            )
            .RunAsync();
}
