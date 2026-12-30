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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Movies;

public static class CollectionImportEdits
{
    public static Task Store(MediaContext context, Collection collection)
    {
        return context
            .Collections.Upsert(collection)
            .On(v => new { v.Id })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        Backdrop = incoming.Backdrop,
                        Poster = incoming.Poster,
                        Title = incoming.Title,
                        Overview = incoming.Overview,
                        Parts = incoming.Parts,
                        LibraryId = incoming.LibraryId,
                        TitleSort = incoming.TitleSort,
                    }
            )
            .RunAsync();
    }

    public static Task LinkToMovies(MediaContext context, IEnumerable<CollectionMovie> rows)
    {
        return context
            .CollectionMovie.UpsertRange(rows)
            .On(v => new { v.MovieId, v.CollectionId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { MovieId = incoming.MovieId, CollectionId = incoming.CollectionId }
            )
            .RunAsync();
    }

    public static Task LinkToLibrary(MediaContext context, Library library, Collection collection)
    {
        return context
            .CollectionLibrary.Upsert(
                new() { LibraryId = library.Id, CollectionId = collection.Id }
            )
            .On(v => new { v.LibraryId, v.CollectionId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { LibraryId = incoming.LibraryId, CollectionId = incoming.CollectionId }
            )
            .RunAsync();
    }
}
