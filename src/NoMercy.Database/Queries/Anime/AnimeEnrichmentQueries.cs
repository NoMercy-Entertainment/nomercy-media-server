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

namespace NoMercy.Database.Queries.Anime;

public static class AnimeEnrichmentQueries
{
    private const string AnimeLibraryType = "anime";

    public static Task<List<ShowLibraryClassification>> ListShowClassificationsAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .Tvs.AsNoTracking()
            .Select(show => new ShowLibraryClassification(
                show.Id,
                show.Title,
                show.FirstAirDate,
                show.Library.Type,
                show.OriginCountry
            ))
            .ToListAsync(ct);

    public static Task<List<AnimeEnrichmentRow>> ShowsAfterAsync(
        MediaContext context,
        int id,
        int limit
    ) => PageAfterAsync(TvRows(context), id, limit);

    public static Task<List<AnimeEnrichmentRow>> MoviesAfterAsync(
        MediaContext context,
        int id,
        int limit
    ) => PageAfterAsync(MovieRows(context), id, limit);

    public static Task<List<AnimeEnrichmentRow>> ShowsByIdAsync(
        MediaContext context,
        List<int> ids
    ) => RowsWithIdsAsync(TvRows(context), ids);

    public static Task<List<AnimeEnrichmentRow>> MoviesByIdAsync(
        MediaContext context,
        List<int> ids
    ) => RowsWithIdsAsync(MovieRows(context), ids);

    private static Task<List<AnimeEnrichmentRow>> PageAfterAsync(
        IQueryable<AnimeEnrichmentRow> rows,
        int id,
        int limit
    ) => rows.Where(row => row.Id > id).Take(limit).ToListAsync();

    private static Task<List<AnimeEnrichmentRow>> RowsWithIdsAsync(
        IQueryable<AnimeEnrichmentRow> rows,
        List<int> ids
    ) => rows.Where(row => ids.Contains(row.Id)).ToListAsync();

    private static IQueryable<AnimeEnrichmentRow> TvRows(MediaContext context) =>
        context
            .Tvs.AsNoTracking()
            .Where(show => show.Library.Type != AnimeLibraryType)
            .OrderBy(show => show.Id)
            .Select(show => new AnimeEnrichmentRow
            {
                Id = show.Id,
                Title = show.Title,
                Date = show.FirstAirDate,
                OriginCountry = show.OriginCountry,
            });

    private static IQueryable<AnimeEnrichmentRow> MovieRows(MediaContext context) =>
        context
            .Movies.AsNoTracking()
            .Where(movie => movie.Library.Type != AnimeLibraryType)
            .OrderBy(movie => movie.Id)
            .Select(movie => new AnimeEnrichmentRow
            {
                Id = movie.Id,
                Title = movie.Title,
                Date = movie.ReleaseDate,
                OriginCountry = movie.OriginCountry,
            });
}
