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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Anime;

namespace NoMercy.Database.Queries.TvShows;

public static class TvImportAnimeEdits
{
    public static Task StoreAnimeThemes(
        MediaContext context,
        IEnumerable<AnimeThemeTv> animeThemeTvs
    )
    {
        return context
            .AnimeThemeTv.UpsertRange(animeThemeTvs.ToArray())
            .On(v => new { v.AnimeThemeId, v.TvId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AnimeThemeId = incoming.AnimeThemeId, TvId = incoming.TvId }
            )
            .RunAsync();
    }

    public static Task StoreAnimeDemographics(
        MediaContext context,
        IEnumerable<AnimeDemographicTv> animeDemographicTvs
    )
    {
        return context
            .AnimeDemographicTv.UpsertRange(animeDemographicTvs.ToArray())
            .On(v => new { v.AnimeDemographicId, v.TvId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AnimeDemographicId = incoming.AnimeDemographicId, TvId = incoming.TvId }
            )
            .RunAsync();
    }

    public static async Task StoreAnimeSeason(
        MediaContext context,
        int tvId,
        int year,
        string quarter
    )
    {
        int seasonId = await ImportAnimeEdits.ResolveAnimeSeasonIdAsync(context, year, quarter);

        await context
            .AnimeSeasonTv.Upsert(new AnimeSeasonTv { AnimeSeasonId = seasonId, TvId = tvId })
            .On(v => new { v.AnimeSeasonId, v.TvId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { AnimeSeasonId = incoming.AnimeSeasonId, TvId = incoming.TvId }
            )
            .RunAsync();
    }

    public static Task<bool> HasAnimeThemesAsync(MediaContext context, int tvId) =>
        context.AnimeThemeTv.AsNoTracking().AnyAsync(t => t.TvId == tvId);

    public static Task<bool> HasAnimeDemographicsAsync(MediaContext context, int tvId) =>
        context.AnimeDemographicTv.AsNoTracking().AnyAsync(d => d.TvId == tvId);
}
