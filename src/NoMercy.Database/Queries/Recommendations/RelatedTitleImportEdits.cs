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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Imports;

namespace NoMercy.Database.Queries.Recommendations;

public static class RelatedTitleImportEdits
{
    public static Task StoreShowSimilarAsync(MediaContext context, IEnumerable<Similar> rows) =>
        ImportRowUpserts.StoreAsync(
            context.Similar,
            rows.ToArray(),
            row => new { row.MediaId, row.TvFromId },
            Copy<Similar>.Show
        );

    public static Task StoreShowRecommendationsAsync(
        MediaContext context,
        IEnumerable<Recommendation> rows
    ) =>
        ImportRowUpserts.StoreAsync(
            context.Recommendations,
            rows.ToArray(),
            row => new { row.MediaId, row.TvFromId },
            Copy<Recommendation>.Show
        );

    public static Task StoreMovieSimilarAsync(MediaContext context, IEnumerable<Similar> rows) =>
        ImportRowUpserts.StoreAsync(
            context.Similar,
            rows,
            row => new { row.MediaId, row.MovieFromId },
            Copy<Similar>.Movie
        );

    public static Task StoreMovieRecommendationsAsync(
        MediaContext context,
        IEnumerable<Recommendation> rows
    ) =>
        ImportRowUpserts.StoreAsync(
            context.Recommendations,
            rows,
            row => new { row.MediaId, row.MovieFromId },
            Copy<Recommendation>.Movie
        );

    private static class Copy<TRow>
        where TRow : class
    {
        internal static readonly Expression<Func<TRow, TRow, TRow>> Show = Build(
            nameof(Similar.TvFromId),
            nameof(Similar.TvToId)
        );

        internal static readonly Expression<Func<TRow, TRow, TRow>> Movie = Build(
            nameof(Similar.MovieFromId),
            nameof(Similar.MovieToId)
        );

        private static Expression<Func<TRow, TRow, TRow>> Build(string from, string to) =>
            ImportRowUpserts.Copy<TRow>(
                to,
                from,
                nameof(Similar.Overview),
                nameof(Similar.Title),
                nameof(Similar.TitleSort),
                nameof(Similar.Backdrop),
                nameof(Similar.Poster),
                nameof(Similar.MediaId)
            );
    }
}
