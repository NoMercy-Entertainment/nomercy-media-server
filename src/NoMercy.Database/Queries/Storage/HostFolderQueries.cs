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
using NoMercy.Database.Models.Storage;

namespace NoMercy.Database.Queries.Storage;

public static class HostFolderQueries
{
    public static Task<List<TResult>> TracksAsync<TResult>(
        MediaContext context,
        Expression<Func<Track, TResult>> projection,
        CancellationToken ct
    ) => WithPathAsync(context.Tracks, projection, ct);

    public static Task<List<TResult>> AlbumsAsync<TResult>(
        MediaContext context,
        Expression<Func<Album, TResult>> projection
    ) => WithPathAsync(context.Albums, projection);

    public static Task<List<TResult>> ArtistsAsync<TResult>(
        MediaContext context,
        Expression<Func<Artist, TResult>> projection
    ) => WithPathAsync(context.Artists, projection);

    public static Task<List<TResult>> FilesAsync<TResult>(
        MediaContext context,
        Expression<Func<VideoFile, TResult>> projection
    ) => WithPathAsync(context.VideoFiles, projection);

    public static Task<List<TResult>> MetadataAsync<TResult>(
        MediaContext context,
        Expression<Func<Metadata, TResult>> projection
    ) => WithPathAsync(context.Metadata, projection);

    private static Task<List<TResult>> WithPathAsync<TRow, TResult>(
        DbSet<TRow> rows,
        Expression<Func<TRow, TResult>> projection,
        CancellationToken ct = default
    )
        where TRow : class =>
        rows.AsNoTracking()
            .Where(row =>
                EF.Property<string>(row, nameof(Track.HostFolder)) != null
                && EF.Property<string>(row, nameof(Track.HostFolder)) != ""
            )
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<Album>> TrackedAlbumAsync(
        MediaContext context,
        Dictionary<Guid, string> albumRepairs
    ) => context.Albums.Where(row => albumRepairs.Keys.Contains(row.Id)).ToListAsync();

    public static Task<List<Artist>> TrackedArtistAsync(
        MediaContext context,
        Dictionary<Guid, string> artistRepairs
    ) => context.Artists.Where(row => artistRepairs.Keys.Contains(row.Id)).ToListAsync();

    public static Task<List<VideoFile>> TrackedVideoFileAsync(
        MediaContext context,
        Dictionary<Ulid, string> videoRepairs
    ) => context.VideoFiles.Where(row => videoRepairs.Keys.Contains(row.Id)).ToListAsync();

    public static Task<List<Metadata>> TrackedMetadataAsync(
        MediaContext context,
        Dictionary<Ulid, string> metadataRepairs
    ) => context.Metadata.Where(row => metadataRepairs.Keys.Contains(row.Id)).ToListAsync();

    public static Task<List<Track>> TrackedTracksAsync(MediaContext context, List<Guid> trackIds) =>
        context.Tracks.Where(track => trackIds.Contains(track.Id)).ToListAsync();

    public static Task<List<Folder>> LocalRootsAsync(
        MediaContext context,
        string localDriverType,
        CancellationToken cancellationToken
    ) =>
        context
            .Folders.AsNoTracking()
            .Where(folder =>
                folder.Path.StartsWith("/")
                && (
                    folder.DriverId == Driver.SystemLocalDriverId
                    || (folder.Driver != null && folder.Driver.Type == localDriverType)
                )
            )
            .ToListAsync(cancellationToken);

    public static IQueryable<VideoFile> FilesOnShare(MediaContext context, string share) =>
        context.VideoFiles.AsNoTracking().IgnoreQueryFilters().Where(file => file.Share == share);

    public static Task<List<TResult>> SlashlessFilesAsync<TResult>(
        IQueryable<VideoFile> files,
        Expression<Func<VideoFile, TResult>> projection,
        CancellationToken ct
    ) => files.Where(file => !file.HostFolder.StartsWith("/")).Select(projection).ToListAsync(ct);

    public static Task<List<TResult>> SlashlessMetadataAsync<TResult>(
        MediaContext context,
        IQueryable<VideoFile> files,
        Expression<Func<Metadata, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .Metadata.AsNoTracking()
            .Where(row => !row.HostFolder.StartsWith("/"))
            .Where(row => files.Any(file => file.MetadataId == row.Id))
            .Select(projection)
            .ToListAsync(ct);

    public static Task<int> MoveMetadataAsync(
        MediaContext context,
        Ulid id,
        string hostFolder,
        CancellationToken ct
    ) =>
        context
            .Metadata.Where(row => row.Id == id)
            .Where(row =>
                !context.Metadata.Any(other =>
                    other.HostFolder == hostFolder && other.Filename == row.Filename
                )
            )
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.HostFolder, hostFolder),
                ct
            );

    public static Task<List<VideoFile>> ForRescanAsync(
        MediaContext context,
        List<Ulid> fileIds,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(file => fileIds.Contains(file.Id))
            .ToListAsync(ct);
}
