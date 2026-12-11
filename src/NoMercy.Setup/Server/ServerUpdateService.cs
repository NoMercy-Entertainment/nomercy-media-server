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

using Microsoft.Extensions.Logging;
using NoMercy.NmSystem.Information;
using NoMercy.Storage;

namespace NoMercy.Setup.Server;

/// <summary>
/// Stages a server update on demand: checks what is already staged, discards a stale
/// binary, and downloads when nothing newer waits. It never swaps the binary and never
/// stops the server; the Launcher or the CLI does that.
/// </summary>
public sealed class ServerUpdateService(
    IStorageDriver storageDriver,
    IStorage storage,
    ILogger<ServerUpdateService> logger
)
{
    public async Task<ServerUpdateOutcome> StageAsync()
    {
        string stagedPath = AppFiles.ServerTempExePath;

        StagingCheck check = ServerUpdateStaging.Check(
            storageDriver,
            Screen.IsDocker,
            Software.GetReleaseVersion(),
            stagedPath,
            AppFiles.ServerExePath,
            path => Software.GetFileVersion(storageDriver, path),
            AppContext.BaseDirectory
        );

        if (check.DiscardedStaleVersion is not null)
            logger.LogInformation(
                "Discarded a stale staged binary ({StagedVersion}) that is not newer than the running server.",
                check.DiscardedStaleVersion
            );

        ServerUpdateOutcome? staged = FromStaging(check, stagedPath);
        if (staged is not null)
            return staged;

        logger.LogInformation("Downloading server update on demand...");
        ServerUpdateResult result = await new Binaries(
            storageDriver,
            storage
        ).DownloadServerUpdate();

        return FromDownload(result, stagedPath);
    }

    /// <summary>The outcome when nothing needs downloading; null when a download should run.</summary>
    public ServerUpdateOutcome? FromStaging(StagingCheck check, string stagedPath)
    {
        switch (check.State)
        {
            case StagingState.ContainerImage:
                return new(ServerUpdateStage.ContainerImage);

            case StagingState.PackageManager:
                return new(ServerUpdateStage.PackageManager);

            case StagingState.AlreadyStaged:
                logger.LogInformation("Update already staged, skipping download.");
                return new(ServerUpdateStage.AlreadyStaged, check.Version, stagedPath);

            case StagingState.BinaryOnDiskIsNewer:
                logger.LogInformation(
                    "Binary on disk is already {OnDiskVersion}, restart will apply the update.",
                    check.Version
                );
                return new(ServerUpdateStage.BinaryOnDiskIsNewer, check.Version);
        }

        return null;
    }

    public ServerUpdateOutcome FromDownload(ServerUpdateResult result, string stagedPath)
    {
        switch (result)
        {
            case ServerUpdateResult.AlreadyUpToDate:
                return new(ServerUpdateStage.AlreadyUpToDate);

            case ServerUpdateResult.UseContainerImage:
                return new(ServerUpdateStage.ContainerImage);

            case ServerUpdateResult.UsePackageManager:
                return new(ServerUpdateStage.PackageManager);

            case ServerUpdateResult.UseInstaller:
                return new(ServerUpdateStage.UseInstaller);

            case ServerUpdateResult.RestartNeeded:
                return new(ServerUpdateStage.RestartNeeded);

            case ServerUpdateResult.NoAssetFound:
                return new(ServerUpdateStage.NoAssetFound);

            case ServerUpdateResult.Downloaded:
                return DownloadedOutcome(stagedPath);

            default:
                return new(ServerUpdateStage.Unexpected);
        }
    }

    private ServerUpdateOutcome DownloadedOutcome(string stagedPath)
    {
        if (!storageDriver.FileExists(stagedPath))
        {
            logger.LogError(
                "Server update staged file missing at {TempPath} after successful download",
                stagedPath
            );
            return new(ServerUpdateStage.StagedFileMissing);
        }

        long fileSize = storageDriver.GetFileSize(stagedPath);
        logger.LogInformation(
            "Server update staged at {TempPath} ({FileSize} bytes)",
            [stagedPath, fileSize]
        );
        return new(ServerUpdateStage.Downloaded, StagedPath: stagedPath, Size: fileSize);
    }
}
