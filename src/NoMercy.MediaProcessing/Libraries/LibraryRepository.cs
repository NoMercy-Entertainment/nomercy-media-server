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

using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Libraries;

public class LibraryRepository(MediaContext context, IStorageDriver storageDriver)
    : ILibraryRepository
{
    public async Task<IEnumerable<MediaFolderExtend>> GetRootFoldersAsync(string path)
    {
        await using MediaScan mediaScan = new(storageDriver);
        return
        [
            .. (await mediaScan.DisableRegexFilter().Process(path, 2)).SelectMany(r =>
                r.SubFolders ?? []
            ),
        ];
    }

    public Task<Library?> GetLibraryWithFolders(Ulid id) =>
        LibraryScanQueries.FindWithFoldersAsync(context, id);

    public Task<Folder?> GetLibraryFolder(Ulid folderId) =>
        LibraryScanQueries.FindTrackedFolderForScanAsync(context, folderId);

    public Task<Library?> GetLibraryByIdWithFolders(Ulid libraryId) =>
        LibraryScanQueries.FindWithFoldersAsync(context, libraryId);

    public async Task<HashSet<string>> GetExistingFolderNamesAsync(
        Ulid libraryId,
        string libraryType
    )
    {
        if (libraryType == MediaTypes.MusicMediaType)
            return await GetAlbumFolderPathsAsync(libraryId);

        List<string?> folders = libraryType switch
        {
            MediaTypes.MovieMediaType => await LibraryScanQueries.MovieFolderNamesAsync(
                context,
                libraryId
            ),
            _ => await LibraryScanQueries.ShowFolderNamesAsync(context, libraryId),
        };
        return
        [
            .. folders
                .OfType<string>()
                .Select(folder => folder.Replace("/", "").NormalizeForComparison()),
        ];
    }

    private async Task<HashSet<string>> GetAlbumFolderPathsAsync(Ulid libraryId)
    {
        List<string?> albums = await LibraryScanQueries.AlbumFolderNamesAsync(context, libraryId);
        List<string?> tracks = await LibraryScanQueries.TrackFolderNamesAsync(context, libraryId);
        return
        [
            .. albums
                .Concat(tracks)
                .OfType<string>()
                .Where(folder => folder.Length > 0)
                .Select(NormalizeAlbumPath),
        ];
    }

    internal static string NormalizeAlbumPath(string path) =>
        string.Join(
            '/',
            path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Select(segment => segment.NormalizeForComparison())
        );

    public void Dispose() => context.Dispose();

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
