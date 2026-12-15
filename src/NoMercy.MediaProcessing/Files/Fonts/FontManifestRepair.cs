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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Storage;
using Serilog.Events;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.MediaProcessing.Files.Fonts;

/// <param name="Repaired">How many fonts.json files were rewritten.</param>
/// <param name="Complete">False when a folder was offline or failed, so a later run must try again.</param>
public readonly record struct FontRepairResult(int Repaired, bool Complete);

/// <summary>
/// Adds the missing "family" key to the fonts.json beside every video the database
/// knows. The folders come from the video file rows, so no disk is crawled. A folder
/// that is offline or fails is skipped and the others are still repaired.
/// </summary>
public sealed class FontManifestRepair(
    IDbContextFactory<MediaContext> contextFactory,
    IStorageFactory storageFactory
)
{
    public const string ManifestName = "fonts.json";

    private static readonly SemaphoreSlim RunLock = new(1, 1);

    private sealed record ShareFolders(string Share, List<string> HostFolders);

    public async Task<FontRepairResult> RunAsync(CancellationToken ct = default)
    {
        await RunLock.WaitAsync(ct);
        try
        {
            int repaired = 0;
            bool complete = true;
            foreach (ShareFolders share in await ListSharesAsync(ct))
            {
                FontRepairResult result = await RepairShareAsync(share, ct);
                repaired += result.Repaired;
                complete &= result.Complete;
            }

            return new(repaired, complete);
        }
        finally
        {
            RunLock.Release();
        }
    }

    private async Task<List<ShareFolders>> ListSharesAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        var rows = await context
            .VideoFiles.AsNoTracking()
            .Where(file => file.HostFolder != "")
            .Select(file => new { file.Share, file.HostFolder })
            .Distinct()
            .ToListAsync(ct);

        return
        [
            .. rows.GroupBy(row => row.Share)
                .Select(group => new ShareFolders(
                    group.Key,
                    [.. group.Select(row => row.HostFolder)]
                )),
        ];
    }

    private async Task<FontRepairResult> RepairShareAsync(ShareFolders share, CancellationToken ct)
    {
        IStorage? storage = await OpenOnlineStorageAsync(share.Share, ct);
        if (storage is null)
            return new(0, Complete: !await IsKnownFolderAsync(share.Share, ct));

        int repaired = 0;
        bool complete = true;
        foreach (string hostFolder in share.HostFolders)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                string path = storage.CombinePath(hostFolder, ManifestName);
                if (FontManifestFileRepair.Repair(storage, path))
                    repaired++;
            }
            catch (Exception ex)
            {
                complete = false;
                Logger.App(
                    $"[FontManifestRepair] {hostFolder}: {ex.Message}",
                    LogEventLevel.Warning
                );
            }
        }

        return new(repaired, complete);
    }

    private async Task<IStorage?> OpenOnlineStorageAsync(string share, CancellationToken ct)
    {
        Folder? folder = await FindFolderAsync(share, ct);
        if (folder is null)
            return null;

        IStorage storage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);
        return IsOnline(storage) switch
        {
            true => storage,
            false => null,
        };
    }

    private async Task<bool> IsKnownFolderAsync(string share, CancellationToken ct) =>
        await FindFolderAsync(share, ct) is not null;

    private async Task<Folder?> FindFolderAsync(string share, CancellationToken ct)
    {
        if (!Ulid.TryParse(share, out Ulid folderId))
            return null;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Folders.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == folderId, ct);
    }

    private static bool IsOnline(IStorage storage)
    {
        try
        {
            return storage.Exists(string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
