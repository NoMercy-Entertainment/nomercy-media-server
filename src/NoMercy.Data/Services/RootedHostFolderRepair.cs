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
using NoMercy.Database.Queries.Storage;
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
        List<Folder> folders = await HostFolderQueries.LocalRootsAsync(
            context,
            LocalDriverType,
            cancellationToken
        );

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
        IQueryable<VideoFile> files = HostFolderQueries.FilesOnShare(context, share);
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
        HostFolderQueries.SlashlessFilesAsync(
            files,
            file => new HostFolderRow<Ulid>(file.Id, file.HostFolder, file.Filename),
            ct
        );

    private static Task<List<HostFolderRow<Ulid>>> SlashlessMetadataAsync(
        MediaContext context,
        IQueryable<VideoFile> files,
        CancellationToken ct
    ) =>
        HostFolderQueries.SlashlessMetadataAsync(
            context,
            files,
            row => new HostFolderRow<Ulid>(row.Id, row.HostFolder, row.Filename),
            ct
        );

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
    ) => HostFolderQueries.MoveMetadataAsync(context, id, hostFolder, ct);

    private async Task QueueRescansAsync(
        MediaContext context,
        List<Ulid> fileIds,
        CancellationToken ct
    )
    {
        if (fileIds.Count == 0)
            return;

        List<VideoFile> files = await HostFolderQueries.ForRescanAsync(context, fileIds, ct);
        await FileRescans.ReReadFilesAsync(
            jobDispatcher,
            context,
            [.. files.Select(file => file.EpisodeId).OfType<int>().Distinct()],
            [.. files.Select(file => file.MovieId).OfType<int>().Distinct()],
            ct
        );
    }
}
