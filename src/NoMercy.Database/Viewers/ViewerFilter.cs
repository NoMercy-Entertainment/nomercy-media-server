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
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Viewers;

/// <summary>Builds the one library-access test every viewer filter uses, for any row that reaches a library.</summary>
internal static class ViewerFilter
{
    private static readonly Expression<Func<Library, Guid, bool>> Seat = (library, viewerId) =>
        library.LibraryUsers.Any(user => user.UserId == viewerId);

    /// <summary>The test "the viewer has a seat in the library <paramref name="library"/> picks from <paramref name="row"/>".</summary>
    public static Expression HasSeat(
        LambdaExpression library,
        ParameterExpression row,
        Expression viewer
    ) =>
        new Swap(
            new Dictionary<ParameterExpression, Expression>
            {
                [Seat.Parameters[0]] = new Swap(
                    new Dictionary<ParameterExpression, Expression>
                    {
                        [library.Parameters[0]] = row,
                    }
                ).Visit(library.Body),
                [Seat.Parameters[1]] = viewer,
            }
        ).Visit(Seat.Body);

    private sealed class Swap(Dictionary<ParameterExpression, Expression> by) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            by.GetValueOrDefault(node, node);
    }
}
