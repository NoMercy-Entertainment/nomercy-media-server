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

namespace NoMercy.Database.Queries.Images;

public static class PaletteQueries<TEntity, TId>
    where TEntity : ColorPaletteTimeStamps
    where TId : struct
{
    public static Task<string?> ReadAsync(MediaContext context, TId id, CancellationToken ct) =>
        ById(context, id)
            .AsNoTracking()
            .Select(entity => entity._colorPalette)
            .FirstOrDefaultAsync(ct);

    public static Task<TEntity?> FindForGenerationAsync(
        MediaContext context,
        TId id,
        CancellationToken ct
    ) => ById(context, id).FirstOrDefaultAsync(ct);

    public static Task<int> StoreAsync(
        MediaContext context,
        TId id,
        string json,
        CancellationToken ct
    ) =>
        ById(context, id)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(entity => entity._colorPalette, json),
                ct
            );

    private static IQueryable<TEntity> ById(MediaContext context, TId id)
    {
        Expression<Func<TEntity, TId>> key = entity =>
            EF.Property<TId>(entity, PaletteBackfillQueries.IdProperty);
        Expression<Func<TId>> parameter = () => id;
        Expression<Func<TEntity, bool>> matches = Expression.Lambda<Func<TEntity, bool>>(
            Expression.Equal(key.Body, parameter.Body),
            key.Parameters
        );
        return context.Set<TEntity>().Where(matches);
    }
}
