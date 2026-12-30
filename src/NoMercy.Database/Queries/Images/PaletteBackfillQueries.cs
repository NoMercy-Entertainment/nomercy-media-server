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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Images;

public static class PaletteBackfillQueries
{
    private const string IdProperty = nameof(Image.Id);
    private const string TmdbImageSite = "https://image.tmdb.org/t/p/";

    public static Task<List<(int Id, string? Palette)>> PendingIntsAsync<TEntity>(
        MediaContext context,
        long cursor,
        int batchSize,
        CancellationToken ct = default
    )
        where TEntity : ColorPaletteTimeStamps =>
        IntPageAsync(rows: Pending<TEntity>(context), cursor: cursor, batchSize: batchSize, ct: ct);

    public static Task<List<(int Id, string? Palette)>> PendingImagesAsync(
        MediaContext context,
        long cursor,
        int batchSize,
        CancellationToken ct = default
    ) =>
        IntPageAsync(
            rows: Pending<Image>(context).Where(image => image.Site == TmdbImageSite),
            cursor: cursor,
            batchSize: batchSize,
            ct: ct
        );

    public static Task<List<(Guid Id, string? Palette)>> PendingGuidsAsync<TEntity>(
        MediaContext context,
        ICollection<Guid> skip,
        int batchSize,
        CancellationToken ct = default
    )
        where TEntity : ColorPaletteTimeStamps =>
        Pending<TEntity>(context)
            .Where(entity => !skip.Contains(EF.Property<Guid>(entity, IdProperty)))
            .OrderBy(entity => EF.Property<Guid>(entity, IdProperty))
            .Take(batchSize)
            .Select(entity => new ValueTuple<Guid, string?>(
                EF.Property<Guid>(entity, IdProperty),
                entity._colorPalette
            ))
            .ToListAsync(ct);

    private static Task<List<(int Id, string? Palette)>> IntPageAsync<TEntity>(
        IQueryable<TEntity> rows,
        long cursor,
        int batchSize,
        CancellationToken ct
    )
        where TEntity : ColorPaletteTimeStamps =>
        rows.Where(entity => EF.Property<int>(entity, IdProperty) > cursor)
            .OrderBy(entity => EF.Property<int>(entity, IdProperty))
            .Take(batchSize)
            .Select(entity => new ValueTuple<int, string?>(
                EF.Property<int>(entity, IdProperty),
                entity._colorPalette
            ))
            .ToListAsync(ct);

    // Keep failed downloads eligible, and keep the terminal no-image marker out.
    private static IQueryable<TEntity> Pending<TEntity>(MediaContext context)
        where TEntity : ColorPaletteTimeStamps =>
        context
            .Set<TEntity>()
            .AsNoTracking()
            .Where(entity =>
                entity._colorPalette == null
                || entity._colorPalette == ""
                || (
                    entity._colorPalette != ColorPalette.NoImageJson
                    && entity._colorPalette.Contains(ColorPalette.ColourlessEntryJson)
                )
            );
}
