// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Images;

public static class ImportedTitlePaletteQueries
{
    public static Task<List<int>> ShowSimilarAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Similar>(context, row => row.TvFromId == id);

    public static Task<List<int>> ShowRecommendationsAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Recommendation>(context, row => row.TvFromId == id);

    public static Task<List<int>> ShowImagesAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Image>(context, row => row.TvId == id);

    public static Task<List<int>> MovieSimilarAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Similar>(context, row => row.MovieFromId == id);

    public static Task<List<int>> MovieRecommendationsAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Recommendation>(context, row => row.MovieFromId == id);

    public static Task<List<int>> MovieImagesAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Image>(context, row => row.MovieId == id);

    public static Task<List<int>> SeasonImagesAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Image>(context, row => row.SeasonId == id);

    public static Task<List<int>> EpisodeImagesAsync(MediaContext context, int id) =>
        MissingPaletteIdsAsync<Image>(context, row => row.EpisodeId == id);

    private static Task<List<int>> MissingPaletteIdsAsync<TEntity>(
        MediaContext context,
        Expression<Func<TEntity, bool>> owner
    )
        where TEntity : ColorPaletteTimeStamps =>
        context
            .Set<TEntity>()
            .AsNoTracking()
            .Where(owner)
            .Where(row => row._colorPalette == null || row._colorPalette == "")
            .Select(row => EF.Property<int>(row, PaletteBackfillQueries.IdProperty))
            .ToListAsync();
}
