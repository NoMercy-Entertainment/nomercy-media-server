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

public static class ImageReferenceQueries
{
    public static Task<List<string?>> PathsAsync(
        MediaContext context,
        Func<MediaContext, IQueryable<string?>> query,
        CancellationToken cancellationToken
    ) => query(context).Distinct().ToListAsync(cancellationToken);

    public static Task<List<InboxItem>> InboxAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) => context.InboxItems.AsNoTracking().ToListAsync(cancellationToken);

    public static IReadOnlyList<TColumn> Columns<TColumn>(
        Func<Type, string, Func<MediaContext, IQueryable<string?>>, TColumn> create
    )
    {
        TColumn Of<TEntity>(
            Func<MediaContext, DbSet<TEntity>> set,
            Expression<Func<TEntity, string?>> column
        )
            where TEntity : class => Describe(set, column, create);
        return
        [
            Of(context => context.Images, x => x.FilePath),
            Of(context => context.Movies, x => x.Poster),
            Of(context => context.Movies, x => x.Backdrop),
            Of(context => context.Tvs, x => x.Poster),
            Of(context => context.Tvs, x => x.Backdrop),
            Of(context => context.Seasons, x => x.Poster),
            Of(context => context.Episodes, x => x.Still),
            Of(context => context.People, x => x.Profile),
            Of(context => context.Collections, x => x.Poster),
            Of(context => context.Collections, x => x.Backdrop),
            Of(context => context.Networks, x => x.Logo),
            Of(context => context.Companies, x => x.Logo),
            Of(context => context.WatchProviders, x => x.Logo),
            Of(context => context.Recommendations, x => x.Poster),
            Of(context => context.Recommendations, x => x.Backdrop),
            Of(context => context.Similar, x => x.Poster),
            Of(context => context.Similar, x => x.Backdrop),
            Of(context => context.Specials, x => x.Poster),
            Of(context => context.Specials, x => x.Backdrop),
            Of(context => context.Specials, x => x.Logo),
            Of(context => context.Libraries, x => x.Image),
            Of(context => context.UserPlaylists, x => x.Cover),
        ];
    }

    private static TColumn Describe<TEntity, TColumn>(
        Func<MediaContext, DbSet<TEntity>> set,
        Expression<Func<TEntity, string?>> column,
        Func<Type, string, Func<MediaContext, IQueryable<string?>>, TColumn> create
    )
        where TEntity : class =>
        create(typeof(TEntity), ColumnName(column), context => set(context).Select(column));

    private static string ColumnName(LambdaExpression column) =>
        column.Body switch
        {
            MemberExpression member => member.Member.Name,
            _ => throw new ArgumentException("Expected a property.", nameof(column)),
        };
}
