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

namespace NoMercy.Database.Queries.Titles;

public static class TitleShapes
{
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
}
