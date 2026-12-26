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
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Watch;

/// <summary>The playlist of each title kind a watch page plays.</summary>
public sealed class WatchPlaylistQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The playlist of the title, or null for a kind or an id that names none.</summary>
    public IWatchList? For(string type, string id, Viewer viewer)
    {
        switch (type)
        {
            case MediaTypes.MovieMediaType when int.TryParse(id, out int movieId):
                return new MovieWatchList(contextFactory, movieId, viewer);
            case MediaTypes.TvMediaType when int.TryParse(id, out int tvId):
                return new TvWatchList(contextFactory, tvId, viewer);
            case MediaTypes.CollectionMediaType when int.TryParse(id, out int collectionId):
                return new CollectionWatchList(contextFactory, collectionId, viewer);
            case MediaTypes.SpecialMediaType when Ulid.TryParse(id, out Ulid specialId):
                return new SpecialWatchList(contextFactory, specialId, viewer);
            default:
                return null;
        }
    }
}
