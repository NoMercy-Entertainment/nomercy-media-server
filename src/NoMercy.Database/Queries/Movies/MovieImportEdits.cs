// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Movies;

public static class MovieImportEdits
{
    public static async Task Add(MediaContext context, Movie movie, bool folderDateIsReal)
    {
        await context
            .Movies.Upsert(movie)
            .On(row => new { row.Id })
            .WhenMatched(UpdateStoredMovie)
            .RunAsync();

        // Without a real folder date, the database owns CreatedAt.
        if (folderDateIsReal)
            await context
                .Movies.Where(m => m.Id == movie.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedAt, t => movie.CreatedAt));

        await context.SaveChangesAsync();

        await context
            .Recommendations.Where(r => r.MediaId == movie.Id && r.MovieToId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.MovieToId, movie.Id));

        await context
            .Similar.Where(r => r.MediaId == movie.Id && r.MovieToId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.MovieToId, movie.Id));
    }

    private static readonly Expression<Func<Movie, Movie, Movie>> UpdateStoredMovie = (
        stored,
        incoming
    ) =>
        new()
        {
            Id = incoming.Id,
            Backdrop = incoming.Backdrop,
            Duration = incoming.Duration,
            ReleaseDate = incoming.ReleaseDate,
            Homepage = incoming.Homepage,
            ImdbId = incoming.ImdbId,
            OriginalLanguage = incoming.OriginalLanguage,
            OriginCountry = incoming.OriginCountry,
            Overview = incoming.Overview,
            Popularity = incoming.Popularity,
            Poster = incoming.Poster,
            Status = incoming.Status,
            Tagline = incoming.Tagline,
            Title = incoming.Title,
            TitleSort = incoming.TitleSort,
            Trailer = incoming.Trailer,
            VoteAverage = incoming.VoteAverage,
            VoteCount = incoming.VoteCount,
            Folder = incoming.Folder,
            LibraryId = incoming.LibraryId,
        };

    public static Task LinkToLibrary(MediaContext context, Library library, Movie movie)
    {
        return context
            .LibraryMovie.Upsert(new(library.Id, movie.Id))
            .On(v => new { v.LibraryId, v.MovieId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { LibraryId = incoming.LibraryId, MovieId = incoming.MovieId }
            )
            .RunAsync();
    }
}
