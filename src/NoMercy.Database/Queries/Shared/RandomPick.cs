// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.NmSystem.Testing;

namespace NoMercy.Database.Queries.Shared;

/// <summary>
/// The order of a random pick: SQL random(). With a pick or the test seed it is a value made from that
/// number and the row's id, so two queries that scan other rows still pick the same row.
/// </summary>
public static class RandomPick
{
    private const long Spread = 2654435761;
    private const long Buckets = 1000003;

    public static IOrderedQueryable<T> InPickOrder<T>(
        this IQueryable<T> rows,
        Expression<Func<T, int>> id,
        int? pick = null
    ) =>
        (RandomSeed.Value ?? pick) switch
        {
            null => rows.OrderBy(_ => EF.Functions.Random()),
            { } seed => rows.OrderBy(Mixed(id, seed)).ThenBy(id),
        };

    // ((id + seed) * Spread) % Buckets, as an expression SQL can run.
    private static Expression<Func<T, long>> Mixed<T>(Expression<Func<T, int>> id, int seed) =>
        Expression.Lambda<Func<T, long>>(
            Expression.Modulo(
                Expression.Multiply(
                    Expression.Add(
                        Expression.Convert(id.Body, typeof(long)),
                        Expression.Constant((long)seed)
                    ),
                    Expression.Constant(Spread)
                ),
                Expression.Constant(Buckets)
            ),
            id.Parameters
        );
}
