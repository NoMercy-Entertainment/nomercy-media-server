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

using NoMercy.Database.Models.Libraries;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Libraries;

public static class LibraryFilters
{
    /// <summary>The libraries <paramref name="userId"/> may see.</summary>
    public static IQueryable<Library> VisibleTo(this IQueryable<Library> libraries, Guid userId) =>
        libraries.Where(library => library.LibraryUsers.Any(user => user.UserId == userId));

    /// <summary>The libraries that hold media; the inbox is a holding place, not a library.</summary>
    public static IQueryable<Library> WithMedia(this IQueryable<Library> libraries) =>
        libraries.Where(library => library.Type != MediaTypes.InboxMediaType);
}
