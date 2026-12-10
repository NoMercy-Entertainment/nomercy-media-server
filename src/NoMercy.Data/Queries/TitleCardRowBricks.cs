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
using System.Reflection;
using NoMercy.Database;
using NoMercy.Database.Models.Common;

namespace NoMercy.Data.Queries;

/// <summary>Query bricks over title cards and the titles they come from: which library, which letter, what order, which part.</summary>
public static class TitleCardRowBricks
{
    public static IQueryable<T> InLibrary<T>(this IQueryable<T> titles, Ulid libraryId)
        where T : class, IHasLibrary => titles.Where(title => title.LibraryId == libraryId);

    /// <summary>The titles in a library <paramref name="userId"/> may see.</summary>
    public static IQueryable<T> VisibleTo<T>(this IQueryable<T> titles, Guid userId)
        where T : class, IHasLibrary =>
        titles.Where(title => title.Library.LibraryUsers.Any(user => user.UserId == userId));

    /// <summary>A card shape that also carries the title's library and when it was added.</summary>
    public static Expression<Func<T, TitleCardRow>> Placed<T>(
        this Expression<Func<T, TitleCardRow>> card
    )
        where T : Timestamps, IHasLibrary
    {
        MemberInitExpression shape = (MemberInitExpression)card.Body;
        ParameterExpression title = card.Parameters[0];

        return Expression.Lambda<Func<T, TitleCardRow>>(
            shape.Update(
                shape.NewExpression,
                [
                    .. shape.Bindings,
                    Bind(nameof(TitleCardRow.LibraryId), title, nameof(IHasLibrary.LibraryId)),
                    Bind(nameof(TitleCardRow.Added), title, nameof(Timestamps.CreatedAt)),
                ]
            ),
            title
        );
    }

    private static MemberAssignment Bind(string row, ParameterExpression title, string source)
    {
        PropertyInfo target = typeof(TitleCardRow).GetProperty(row)!;
        return Expression.Bind(
            target,
            Expression.Convert(Expression.Property(title, source), target.PropertyType)
        );
    }

    /// <summary>The titles listed under one letter: A to Z by the first letter, "#" for the rest.</summary>
    public static IQueryable<TitleCardRow> FromLetter(
        this IQueryable<TitleCardRow> rows,
        string letter
    )
    {
        if (letter is "#" or "_")
            return rows.Where(row =>
                string.Compare(row.TitleSort, "a") < 0 || string.Compare(row.TitleSort, "{") >= 0
            );

        string prefix = letter.ToLowerInvariant();
        return rows.Where(row => row.TitleSort.StartsWith(prefix));
    }

    /// <summary>Title order; the kind and id break a tie, so every row has one place and a cursor can resume after it.</summary>
    public static IOrderedQueryable<TitleCardRow> ByTitle(this IQueryable<TitleCardRow> rows) =>
        rows.OrderBy(row => row.TitleSort).ThenBy(row => row.Kind).ThenBy(row => row.Id);

    /// <summary>The <paramref name="count"/> rows in title order after <paramref name="cursor"/>.</summary>
    public static IQueryable<TitleCardRow> After(
        this IQueryable<TitleCardRow> rows,
        TitleCursor cursor,
        int count
    ) =>
        rows.Where(row =>
                string.Compare(row.TitleSort, cursor.TitleSort) > 0
                || (
                    row.TitleSort == cursor.TitleSort
                    && (
                        string.Compare(row.Kind, cursor.Kind) > 0
                        || (row.Kind == cursor.Kind && row.Id > cursor.Id)
                    )
                )
            )
            .ByTitle()
            .Take(count);
}
