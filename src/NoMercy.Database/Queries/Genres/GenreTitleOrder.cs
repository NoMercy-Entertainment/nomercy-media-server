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

using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Genres;

public static class GenreTitleOrder
{
    /// <summary>A genre's movies by id, then its shows by id: the order today's home shuffles from.
    /// The database gives no order of its own, and one test seed must give one row order.</summary>
    public static IEnumerable<GenreTitle> MoviesThenShowsById(
        this IEnumerable<GenreTitle> titles
    ) =>
        titles
            .OrderBy(title => title.Kind != MediaTypes.MovieMediaType)
            .ThenBy(title => title.TitleId);
}
