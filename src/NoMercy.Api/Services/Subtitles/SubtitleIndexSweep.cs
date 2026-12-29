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

using NoMercy.Api.Middleware;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Storage;

namespace NoMercy.Api.Services.Subtitles;

/// <summary>Removes the indexes of subtitle files that are gone or changed.</summary>
public sealed class SubtitleIndexSweep(
    string cacheFolder,
    IServedFolderRegistry folders,
    IStorageFactory storageFactory
) : ICacheSweep
{
    // A younger partial file may still be in the middle of its write.
    private static readonly TimeSpan PartialGrace = TimeSpan.FromHours(1);

    public Task SweepAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Sweep(cancellationToken), cancellationToken);

    private void Sweep(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(cacheFolder))
            return;

        foreach (string path in Directory.GetFiles(cacheFolder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsStale(path))
                Remove(path);
        }
    }

    private bool IsStale(string path)
    {
        if (path.EndsWith(".tmp", StringComparison.Ordinal))
            return File.GetLastWriteTimeUtc(path) < DateTime.UtcNow - PartialGrace;

        return SubtitleIndexFile.TryReadOrigin(path) is not { } origin || !IsCurrent(origin);
    }

    private bool IsCurrent(SubtitleIndexOrigin origin)
    {
        int slash = origin.Key.IndexOf('/');
        if (
            slash < 0
            || !Ulid.TryParse(origin.Key[..slash], out Ulid folderId)
            || !folders.TryGet(folderId, out FolderRef folder)
        )
            return false;

        string source = origin.Key[(slash + 1)..];
        try
        {
            IStorage storage = storageFactory.For(folderId, folder.DriverId, folder.SubPath);
            return storage.Exists(source)
                && storage.Size(source) == origin.Size
                && storage.LastModified(source).UtcTicks == origin.ModifiedTicks;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A storage that cannot be asked is no proof that the file is gone.
            return true;
        }
    }

    private static void Remove(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // In use; the next night takes it.
        }
    }
}
