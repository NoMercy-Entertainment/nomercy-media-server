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

public static class LibraryFileQueries
{
    public static Task<Library?> WithTitleAsync(
        MediaContext context,
        Ulid libraryId,
        int titleId
    ) =>
        context
            .Libraries.AsTracking()
            .Where(library => library.Id == libraryId)
            .Include(library => library.FolderLibraries)
                .ThenInclude(link => link.Folder)
            .Include(link => link.LibraryMovies.Where(movieLink => movieLink.Movie.Id == titleId))
                .ThenInclude(movieLink => movieLink.Movie)
            .Include(link => link.LibraryTvs.Where(showLink => showLink.Tv.Id == titleId))
                .ThenInclude(showLink => showLink.Tv)
            .FirstOrDefaultAsync();

    public static Task<List<Library>> WithFileMetadataAsync(MediaContext context) =>
        LibraryScanQueries
            .WithFolders(context.Libraries)
            .Include(library => library.LibraryTvs)
                .ThenInclude(showLink => showLink.Tv)
                    .ThenInclude(show => show.Episodes)
                        .ThenInclude(episode => episode.VideoFiles)
                            .ThenInclude(file => file.Metadata)
            .Include(library => library.LibraryMovies)
                .ThenInclude(movieLink => movieLink.Movie)
                    .ThenInclude(movie => movie.VideoFiles)
                        .ThenInclude(file => file.Metadata)
            .Include(library => library.AlbumLibraries)
                .ThenInclude(albumLink => albumLink.Album)
                    .ThenInclude(album => album.Metadata)
            .ToListAsync();

    public static Task<Library?> WithLinksAsync(
        MediaContext context,
        Ulid library,
        CancellationToken ct
    ) =>
        context
            .Libraries.AsNoTracking()
            .Include(item => item.FolderLibraries)
            .FirstOrDefaultAsync(item => item.Id == library, ct);

    public static Task<bool> ExistsAsync(MediaContext context, Ulid id, CancellationToken ct) =>
        context.Libraries.AsNoTracking().AnyAsync(library => library.Id == id, ct);
}
