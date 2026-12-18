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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Progress;

/// <summary>The history rows one user has for one title; null when the type names no title.</summary>
internal static class WatchHistoryTitle
{
    public static IQueryable<WatchHistory>? Rows(
        MediaContext context,
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId
    )
    {
        IQueryable<WatchHistory> query = context
            .WatchHistory.AsNoTracking()
            .Where(row => row.UserId == userId);

        return type switch
        {
            MediaTypes.MovieMediaType when intId is not null => query.Where(row =>
                row.MovieId == intId
            ),
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType when intId is not null =>
                query.Where(row => row.TvId == intId),
            MediaTypes.CollectionMediaType when intId is not null => query.Where(row =>
                row.CollectionId == intId
            ),
            MediaTypes.SpecialMediaType when ulidId is not null => query.Where(row =>
                row.SpecialId == ulidId
            ),
            _ => null,
        };
    }
}
