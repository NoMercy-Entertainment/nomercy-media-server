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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Anime;

namespace NoMercy.Database.Queries.Movies;

public static class MovieImportAnimeEdits
{
    public static Task StoreAnimeThemes(
        MediaContext context,
        IEnumerable<AnimeThemeMovie> animeThemeMovies
    )
    {
        return context
            .AnimeThemeMovie.UpsertRange(animeThemeMovies.ToArray())
            .On(v => new { v.AnimeThemeId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AnimeThemeId = incoming.AnimeThemeId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }

    public static Task StoreAnimeDemographics(
        MediaContext context,
        IEnumerable<AnimeDemographicMovie> animeDemographicMovies
    )
    {
        return context
            .AnimeDemographicMovie.UpsertRange(animeDemographicMovies.ToArray())
            .On(v => new { v.AnimeDemographicId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        AnimeDemographicId = incoming.AnimeDemographicId,
                        MovieId = incoming.MovieId,
                    }
            )
            .RunAsync();
    }

    public static async Task StoreAnimeSeason(
        MediaContext context,
        int movieId,
        int year,
        string quarter
    )
    {
        int seasonId = await ImportAnimeEdits.ResolveAnimeSeasonIdAsync(context, year, quarter);

        await context
            .AnimeSeasonMovie.Upsert(
                new AnimeSeasonMovie { AnimeSeasonId = seasonId, MovieId = movieId }
            )
            .On(v => new { v.AnimeSeasonId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AnimeSeasonId = incoming.AnimeSeasonId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }

    public static Task<bool> HasAnimeThemesAsync(MediaContext context, int movieId) =>
        context.AnimeThemeMovie.AsNoTracking().AnyAsync(t => t.MovieId == movieId);

    public static Task<bool> HasAnimeDemographicsAsync(MediaContext context, int movieId) =>
        context.AnimeDemographicMovie.AsNoTracking().AnyAsync(d => d.MovieId == movieId);
}
