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

namespace NoMercy.Database.Queries.Libraries;

public static class TitleFolderMoveEdits
{
    public static Task<Tv?> FindShowAsync(MediaContext context, int id) =>
        context
            .Tvs.Include(show => show.Library)
                .ThenInclude(library => library.FolderLibraries)
                    .ThenInclude(link => link.Folder)
            .Include(show => show.Episodes)
                .ThenInclude(episode => episode.VideoFiles)
            .FirstOrDefaultAsync(show => show.Id == id);

    public static Task<Movie?> FindMovieAsync(MediaContext context, int id) =>
        context
            .Movies.Include(movie => movie.Library)
                .ThenInclude(library => library.FolderLibraries)
                    .ThenInclude(link => link.Folder)
            .Include(movie => movie.VideoFiles)
            .FirstOrDefaultAsync(movie => movie.Id == id);

    public static Task<FolderLibrary?> FindTargetLibraryAsync(
        MediaContext context,
        Ulid folderId
    ) =>
        context
            .FolderLibrary.Include(link => link.Library)
            .Include(link => link.Folder)
            .FirstOrDefaultAsync(link => link.FolderId == folderId);

    public static async Task SaveMovedShowAsync(MediaContext context, Tv show, Ulid libraryId)
    {
        LibraryTv? link = await context.LibraryTv.FirstOrDefaultAsync(link => link.TvId == show.Id);
        if (link is not null)
        {
            context.LibraryTv.Remove(link);
            context.LibraryTv.Add(new(libraryId, show.Id));
        }
        await context.SaveChangesAsync();
    }

    public static async Task SaveMovedMovieAsync(MediaContext context, Movie movie, Ulid libraryId)
    {
        LibraryMovie? link = await context.LibraryMovie.FirstOrDefaultAsync(link =>
            link.MovieId == movie.Id
        );
        if (link is not null)
        {
            context.LibraryMovie.Remove(link);
            context.LibraryMovie.Add(new(libraryId, movie.Id));
        }
        await context.SaveChangesAsync();
    }
}
