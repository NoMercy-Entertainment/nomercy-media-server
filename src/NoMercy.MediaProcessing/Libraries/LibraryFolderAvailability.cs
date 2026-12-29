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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Configuration;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Libraries;

public sealed class LibraryFolderAvailability(
    IStorageFactory storageFactory,
    IOptions<ServerConfig> settings,
    ILogger<LibraryFolderAvailability> logger
) : ILibraryFolderAvailability
{
    private readonly ConcurrentDictionary<ProbeTarget, Lazy<Task<bool>>> _probes = new();

    public async Task<bool> IsPresentAsync(
        Ulid folderId,
        Ulid driverId,
        string path,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        TimeSpan timeout = TimeSpan.FromMilliseconds(
            Math.Max(1, settings.Value.LibraryFolderProbeTimeoutMilliseconds)
        );
        // A timed-out synchronous driver can still be running when the page is opened again.
        Lazy<Task<bool>> probe = _probes.GetOrAdd(new(folderId, driverId, path), target =>
            new(() => Task.Run(() => Probe(target)))
        );
        try
        {
            return await probe.Value.WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            logger.LogWarning("Storage probe for library folder {FolderId} timed out", folderId);
            return false;
        }
    }

    private bool Probe(ProbeTarget target)
    {
        try
        {
            return IsPresent(
                storageFactory: storageFactory,
                folderId: target.FolderId,
                driverId: target.DriverId,
                path: target.Path
            );
        }
        catch (Exception exception)
        {
            // Drivers can surface different errors for an offline or misconfigured folder.
            logger.LogWarning(
                exception,
                "Storage probe for library folder {FolderId} failed",
                target.FolderId
            );
            return false;
        }
        finally
        {
            _probes.TryRemove(target, out _);
        }
    }

    internal static bool IsPresent(
        IStorageFactory storageFactory,
        Ulid folderId,
        Ulid driverId,
        string path
    )
    {
        IStorage storage = storageFactory.For(folderId, driverId, string.Empty);

        return storage.Driver.DirectoryExists(storage.ResolveBackendPath(path));
    }

    private readonly record struct ProbeTarget(Ulid FolderId, Ulid DriverId, string Path);
}
