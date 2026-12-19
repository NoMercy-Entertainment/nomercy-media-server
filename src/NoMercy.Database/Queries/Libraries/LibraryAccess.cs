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

using NoMercy.Database.Models.Common;

namespace NoMercy.Database.Queries.Libraries;

/// <summary>Query bricks that keep to the libraries one user can see.</summary>
public static class LibraryAccess
{
    /// <summary>
    /// Filters entities to only those belonging to libraries the user has access to.
    /// Works with any entity that has a Library navigation property (Movie, Tv, Collection, Album).
    /// </summary>
    public static IQueryable<T> ForUser<T>(this IQueryable<T> query, Guid userId)
        where T : class, IHasLibrary
    {
        return query.Where(entity => entity.Library.LibraryUsers.Any(u => u.UserId == userId));
    }
}
