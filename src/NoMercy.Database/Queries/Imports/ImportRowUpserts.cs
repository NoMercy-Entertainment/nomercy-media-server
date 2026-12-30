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

namespace NoMercy.Database.Queries.Imports;

internal static class ImportRowUpserts
{
    internal static Task StoreOneAsync<TRow>(
        DbSet<TRow> table,
        TRow row,
        Expression<Func<TRow, object>> conflictKey,
        Expression<Func<TRow, TRow, TRow>> update
    )
        where TRow : class => table.Upsert(row).On(conflictKey).WhenMatched(update).RunAsync();

    internal static Task StoreAsync<TRow>(
        DbSet<TRow> table,
        IEnumerable<TRow> rows,
        Expression<Func<TRow, object>> conflictKey,
        Expression<Func<TRow, TRow, TRow>> update
    )
        where TRow : class =>
        table.UpsertRange(rows).On(conflictKey).WhenMatched(update).RunAsync();

    internal static Expression<Func<TRow, TRow, TRow>> Copy<TRow>(params string[] properties)
        where TRow : class
    {
        ParameterExpression stored = Expression.Parameter(typeof(TRow), "stored");
        ParameterExpression incoming = Expression.Parameter(typeof(TRow), "incoming");
        IEnumerable<MemberBinding> bindings = properties.Select(property =>
        {
            MemberExpression value = Expression.Property(incoming, property);
            return Expression.Bind(value.Member, value);
        });
        MemberInitExpression copy = Expression.MemberInit(Expression.New(typeof(TRow)), bindings);
        return Expression.Lambda<Func<TRow, TRow, TRow>>(copy, stored, incoming);
    }
}
