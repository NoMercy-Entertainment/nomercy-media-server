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
using NoMercy.Storage;

namespace NoMercy.Data.Services;

/// <summary>A stored folder, with the file in it; no filename means the folder itself.</summary>
internal sealed record HostFolderRow<TId>(TId Id, string HostFolder, string? Filename);

/// <summary>
/// Proves host folder repairs on disk: the stored path addresses nothing else and the
/// repaired path is there. A row that cannot be checked is left alone.
/// </summary>
internal sealed class HostFolderRepairFinder(IStorageDriver storageDriver, ILogger logger)
{
    public Dictionary<TId, string> Find<TId>(
        IReadOnlyList<HostFolderRow<TId>> rows,
        Func<string, string?> repair,
        string table,
        CancellationToken cancellationToken
    )
        where TId : notnull
    {
        Dictionary<TId, string> repairs = [];
        foreach (HostFolderRow<TId> row in rows)
        {
            if (cancellationToken.IsCancellationRequested)
                break;
            try
            {
                if (repair(row.HostFolder) is { } repaired && IsProven(row, repaired))
                    repairs[row.Id] = repaired;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "{Table} {Id} left alone while checking its host folder",
                    table,
                    row.Id
                );
            }
        }
        return repairs;
    }

    private bool IsProven<TId>(HostFolderRow<TId> row, string repairedFolder)
    {
        string stored = PathOf(row.HostFolder, row.Filename);
        string repaired = PathOf(repairedFolder, row.Filename);

        // With "/" as the working folder a slashless path still opens the same file.
        bool isOtherFile =
            Exists(stored, row.Filename)
            && storageDriver.GetFullPath(stored) != storageDriver.GetFullPath(repaired);
        return !isOtherFile && Exists(repaired, row.Filename);
    }

    private string PathOf(string folder, string? filename) =>
        filename switch
        {
            null => folder,
            _ => storageDriver.CombinePath(folder, filename),
        };

    private bool Exists(string path, string? filename) =>
        filename switch
        {
            null => storageDriver.DirectoryExists(path),
            _ => storageDriver.FileExists(path),
        };
}
