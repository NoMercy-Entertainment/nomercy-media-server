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
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Maintenance;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Storage;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Storage;

namespace NoMercy.Data.Services;

/// <summary>
/// Gives video rows of a local folder the leading slash an older scan dropped, and queues
/// a rescan of their titles, because subtitles and fonts were read through the wrong path.
/// </summary>
public sealed class RootedHostFolderRepair(
    IDbContextFactory<MediaContext> contextFactory,
    IStorageDriver storageDriver,
    IJobDispatcher jobDispatcher,
    ILogger<RootedHostFolderRepair> logger
) : IRootedHostFolderRepair
{
    private const string LocalDriverType = "local";

    private readonly HostFolderRepairFinder _finder = new(storageDriver, logger);

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(
            cancellationToken
        );
        List<Folder> folders = await context
            .Folders.AsNoTracking()
            .Where(folder =>
                folder.Path.StartsWith("/")
                && (
                    folder.DriverId == Driver.SystemLocalDriverId
                    || (folder.Driver != null && folder.Driver.Type == LocalDriverType)
                )
            )
            .ToListAsync(cancellationToken);

        List<Ulid> repaired = [];
        foreach (Folder folder in folders)
            repaired.AddRange(await RepairFolderAsync(context, folder, cancellationToken));

        await QueueRescansAsync(context, repaired, cancellationToken);
        return repaired.Count;
    }

    private async Task<IReadOnlyCollection<Ulid>> RepairFolderAsync(
        MediaContext context,
        Folder folder,
        CancellationToken ct
    )
    {
        string share = folder.Id.ToString();
        IQueryable<VideoFile> files = context
            .VideoFiles.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(file => file.Share == share);
        string? Repair(string hostFolder) => HostFolderPath.RestoreRoot(hostFolder, folder.Path);
        Dictionary<Ulid, string> fileRepairs = _finder.Find(
            await SlashlessFilesAsync(files, ct),
            Repair,
            "VideoFile",
            ct
        );
        Dictionary<Ulid, string> metadataRepairs = _finder.Find(
            await SlashlessMetadataAsync(context, files, ct),
            Repair,
            "Metadata",
            ct
        );

        await ApplyAsync(context, fileRepairs, metadataRepairs, ct);
        return fileRepairs.Keys;
    }

    private static Task<List<HostFolderRow<Ulid>>> SlashlessFilesAsync(
        IQueryable<VideoFile> files,
        CancellationToken ct
    ) =>
        files
            .Where(file => !file.HostFolder.StartsWith("/"))
            .Select(file => new HostFolderRow<Ulid>(file.Id, file.HostFolder, file.Filename))
            .ToListAsync(ct);

    private static Task<List<HostFolderRow<Ulid>>> SlashlessMetadataAsync(
        MediaContext context,
        IQueryable<VideoFile> files,
        CancellationToken ct
    ) =>
        context
            .Metadata.AsNoTracking()
            .Where(row => !row.HostFolder.StartsWith("/"))
            .Where(row => files.Any(file => file.MetadataId == row.Id))
            .Select(row => new HostFolderRow<Ulid>(row.Id, row.HostFolder, row.Filename))
            .ToListAsync(ct);

    private static async Task ApplyAsync(
        MediaContext context,
        Dictionary<Ulid, string> fileRepairs,
        Dictionary<Ulid, string> metadataRepairs,
        CancellationToken ct
    )
    {
        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync(ct);
        foreach ((Ulid id, string hostFolder) in fileRepairs)
            await context.MoveVideoFileAsync(id, hostFolder, ct);
        foreach ((Ulid id, string hostFolder) in metadataRepairs)
            await MoveMetadataAsync(context, id, hostFolder, ct);
        await transaction.CommitAsync(ct);
    }

    // A right row beside the old one wins: the rescan links the video file to it.
    private static Task<int> MoveMetadataAsync(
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

    private async Task QueueRescansAsync(
        MediaContext context,
        List<Ulid> fileIds,
        CancellationToken ct
    )
    {
        if (fileIds.Count == 0)
            return;

        List<VideoFile> files = await context
            .VideoFiles.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(file => fileIds.Contains(file.Id))
            .ToListAsync(ct);
        await FileRescans.ReReadFilesAsync(
            jobDispatcher,
            context,
            [.. files.Select(file => file.EpisodeId).OfType<int>().Distinct()],
            [.. files.Select(file => file.MovieId).OfType<int>().Distinct()],
            ct
        );
    }
}
