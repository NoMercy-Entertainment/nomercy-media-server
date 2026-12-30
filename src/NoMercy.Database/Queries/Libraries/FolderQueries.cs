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
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Queries.Libraries;

/// <summary>The library folders, read.</summary>
public sealed class FolderQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<Folder?> GetFolderByIdAsync(Ulid folderId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await WithLibraries(
                context
                    .Folders.Where(folder => folder.Id == folderId)
                    .Include(folder => folder.Driver)
            )
            .FirstOrDefaultAsync();
    }

    public static Task<Folder?> FindWithLibrariesAsync(
        MediaContext context,
        Ulid folderId,
        CancellationToken ct
    ) =>
        WithLibraries(context.Folders.AsNoTracking())
            .FirstOrDefaultAsync(folder => folder.Id == folderId, ct);

    public static Task<Folder?> FindAsync(
        MediaContext context,
        Ulid folderId,
        CancellationToken ct
    ) => context.Folders.AsNoTracking().FirstOrDefaultAsync(folder => folder.Id == folderId, ct);

    public static Task<List<Folder>> FindByIdsAsync(
        MediaContext context,
        HashSet<Ulid> ids,
        CancellationToken ct
    ) => context.Folders.AsNoTracking().Where(folder => ids.Contains(folder.Id)).ToListAsync(ct);

    private static IQueryable<Folder> WithLibraries(IQueryable<Folder> folders) =>
        folders.Include(folder => folder.FolderLibraries).ThenInclude(link => link.Library);

    public static Task<Dictionary<Ulid, Folder>> FindWithDriversAsync(
        MediaContext context,
        IReadOnlyList<Ulid> folderIds,
        CancellationToken ct
    ) =>
        context
            .Folders.AsNoTracking()
            .Include(folder => folder.Driver)
            .Where(folder => folderIds.Contains(folder.Id))
            .ToDictionaryAsync(folder => folder.Id, ct);

    public async Task<Folder?> GetFirstFolderOfLibraryAsync(
        Ulid libraryId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .FolderLibrary.Where(link => link.LibraryId == libraryId)
            .AsNoTracking()
            .Select(link => link.Folder)
            .OrderBy(folder => folder.Path)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Folder?> GetFolderByPathAsync(string requestPath)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        string path = NormalizeSeparators(requestPath);
        return await context.Folders.FirstOrDefaultAsync(folder => folder.Path == path);
    }

    // Folder.Path stores forward slashes, so a Windows lookup path must match that form.
    private static string NormalizeSeparators(string path) => path.Replace('\\', '/');

    /// <summary>
    /// Composite (DriverId, Path) lookup — matches the real unique index. Use
    /// this instead of <see cref="GetFolderByPathAsync"/> whenever the caller
    /// already knows which driver they want; same sub-path on two different
    /// drivers is legitimate (e.g. NFS+S3 mirrors).
    /// </summary>
    public async Task<Folder?> GetFolderByDriverAndPathAsync(Ulid driverId, string requestPath)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        string path = NormalizeSeparators(requestPath);
        return await context.Folders.FirstOrDefaultAsync(f =>
            f.DriverId == driverId && f.Path == path
        );
    }

    public async Task<List<Folder>> GetFoldersByIdsAsync(Ulid[] folderIds)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.Folders.Where(folder => folderIds.Contains(folder.Id)).ToListAsync();
    }

    public async Task<List<Folder>> GetFoldersByLibraryIdAsync(Ulid libraryId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .FolderLibrary.Where(fl => fl.LibraryId == libraryId)
            .Select(fl => fl.Folder)
            .ToListAsync();
    }

    public async Task<Folder?> GetFolderById(Ulid folderId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.Folders.Where(folder => folder.Id == folderId).FirstOrDefaultAsync();
    }

    public async Task<Folder?> GetFolderByPath(string path)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        string normalized = NormalizeSeparators(path);
        return await context.Folders.FirstOrDefaultAsync(folder => folder.Path == normalized);
    }

    public async Task<List<Folder>> GetAllFoldersAsync(CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.Folders.AsNoTracking().ToListAsync(ct);
    }

    public async Task<List<Folder>> GetStorageFoldersAsync(CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await WithLibraries(context.Folders.AsNoTracking()).ToListAsync(ct);
    }
}
