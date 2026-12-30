// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Music;

public static class CoverRenameQueries
{
    public static IQueryable<Album> Albums(MediaContext context) =>
        context.Albums.Where(row => row.Cover != null);

    public static IQueryable<Artist> Artists(MediaContext context) =>
        context.Artists.Where(row => row.Cover != null);
}
