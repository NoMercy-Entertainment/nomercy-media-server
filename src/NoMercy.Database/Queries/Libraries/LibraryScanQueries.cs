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

public static class LibraryScanQueries
{
    public static Task<List<Ulid>> IdsAsync(MediaContext context, CancellationToken ct) =>
        context.Libraries.AsNoTracking().Select(library => library.Id).ToListAsync(ct);

    public static Task<List<(Ulid Id, int Interval)>> RefreshIntervalsAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .Libraries.AsNoTracking()
            .Select(library => new ValueTuple<Ulid, int>(library.Id, library.AutoRefreshInterval))
            .ToListAsync(ct);

    public static Task<Library> RequireTrackedWithFoldersAsync(
        MediaContext context,
        Ulid libraryId,
        CancellationToken ct = default
    ) => TrackedWithFolders(context, libraryId).FirstAsync(ct);

    public static Task<Library?> FindTrackedWithFoldersAsync(
        MediaContext context,
        Ulid libraryId,
        CancellationToken ct = default
    ) => TrackedWithFolders(context, libraryId).FirstOrDefaultAsync(ct);

    private static IQueryable<Library> TrackedWithFolders(MediaContext context, Ulid libraryId) =>
        WithFolders(context.Libraries.Where(library => library.Id == libraryId));

    public static Task<Library?> FindAsync(MediaContext context, Ulid id, CancellationToken ct) =>
        context.Libraries.AsNoTracking().FirstOrDefaultAsync(library => library.Id == id, ct);

    public static Library? FindTrackedWithFolders(MediaContext context, Ulid id) =>
        WithFolders(context.Libraries).FirstOrDefault(library => library.Id == id);

    public static Library GetTrackedWithFolders(MediaContext context, Ulid id) =>
        TrackedWithFolders(context, id).First();

    public static Task<Library> GetTrackedByTypeWithFoldersAsync(
        MediaContext context,
        string type
    ) => WithFolders(context.Libraries.Where(library => library.Type == type)).FirstAsync();

    public static Task<bool> HasAlbumsAsync(MediaContext context, Ulid libraryId) =>
        context.AlbumLibrary.AnyAsync(link => link.LibraryId == libraryId);

    public static Folder[] ListTrackedFoldersWithDrivers(MediaContext context, Ulid libraryId) =>
        [
            .. context
                .FolderLibrary.Where(link => link.LibraryId == libraryId)
                .Include(link => link.Folder)
                    .ThenInclude(folder => folder.Driver)
                .Select(link => link.Folder),
        ];

    public static List<Library> ListTrackedLibrariesWithFolders(MediaContext context) =>
        [.. WithFolders(context.Libraries)];

    internal static IQueryable<Library> WithFolders(IQueryable<Library> libraries) =>
        libraries.Include(library => library.FolderLibraries).ThenInclude(link => link.Folder);

    public static Task<List<Folder>> ListFoldersAsync(
        MediaContext context,
        Ulid libraryId,
        CancellationToken ct
    ) =>
        context
            .FolderLibrary.AsNoTracking()
            .Where(link => link.LibraryId == libraryId)
            .Select(link => link.Folder)
            .ToListAsync(ct);

    public static Task<Library?> FindWithFoldersAsync(
        MediaContext context,
        Ulid id,
        CancellationToken ct = default
    ) =>
        WithFolders(context.Libraries.AsNoTracking())
            .FirstOrDefaultAsync(library => library.Id == id, ct);

    public static Task<Folder?> FindTrackedFolderForScanAsync(
        MediaContext context,
        Ulid folderId
    ) =>
        context
            .Folders.Include(folder => folder.FolderLibraries)
                .ThenInclude(link => link.Library)
                    .ThenInclude(library => library.FolderLibraries)
                        .ThenInclude(link => link.Folder)
            .Include(folder => folder.EncodingPresetFolders)
                .ThenInclude(link => link.Preset)
            .FirstOrDefaultAsync(folder => folder.Id == folderId);

    public static Task<List<string?>> MovieFolderNamesAsync(MediaContext context, Ulid id) =>
        context
            .LibraryMovie.Where(link => link.LibraryId == id)
            .Include(link => link.Movie)
            .Select(link => link.Movie.Folder)
            .ToListAsync();

    public static Task<List<string?>> ShowFolderNamesAsync(MediaContext context, Ulid id) =>
        context
            .LibraryTv.Where(link => link.LibraryId == id)
            .Include(link => link.Tv)
            .Select(link => link.Tv.Folder)
            .ToListAsync();

    public static Task<List<string?>> AlbumFolderNamesAsync(MediaContext context, Ulid id) =>
        context
            .AlbumLibrary.Where(link => link.LibraryId == id)
            .Select(link => link.Album.Folder)
            .ToListAsync();

    public static Task<List<string?>> TrackFolderNamesAsync(MediaContext context, Ulid id) =>
        context
            .LibraryTrack.Where(link => link.LibraryId == id)
            .Select(link => link.Track.Folder)
            .Distinct()
            .ToListAsync();

    public static string? MatchExistingRoot(MediaContext context, string path) =>
        context
            .Libraries.Include(library => library.FolderLibraries)
                .ThenInclude(link => link.Folder)
            .SelectMany(library => library.FolderLibraries)
            .FirstOrDefault(link => path.Contains(link.Folder.Path))
            ?.Folder.Path;

    public static Task<List<Folder>> ListPresetFoldersForLibraryTypeAsync(
        MediaContext context,
        string libraryType,
        CancellationToken ct
    ) =>
        context
            .Folders.AsNoTracking()
            .Include(folder => folder.EncodingPresetFolders)
            .Include(folder => folder.FolderLibraries)
                .ThenInclude(link => link.Library)
            .Where(folder => folder.FolderLibraries.Any(link => link.Library.Type == libraryType))
            .ToListAsync(ct);
}
