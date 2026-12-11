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

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using NoMercy.Storage;

namespace NoMercy.Encoder.Orchestration;

public interface ISourceStager
{
    /// <summary>
    /// Copies <paramref name="localPath"/> to the local transcode disk when it sits
    /// on a network share and the disk has room. Returns null when nothing was
    /// copied; the caller then reads the original path.
    /// </summary>
    /// <param name="hostStopping">
    /// When canceled at disposal the copy is kept, so the resumed run reuses it.
    /// </param>
    /// <param name="keepAfterDispose">
    /// The copy outlives the lease; <see cref="Release"/> removes it when the job ends.
    /// </param>
    Task<LocalPathLease?> TryStageAsync(
        string localPath,
        CancellationToken ct,
        CancellationToken hostStopping = default,
        bool keepAfterDispose = false
    );

    /// <summary>Removes the staged copy of <paramref name="localPath"/>, if one exists.</summary>
    void Release(string localPath);
}

// ffmpeg reads a share in 32 KB blocks (0.8 MB/s measured); parallel 4 MB reads
// reach 74 MB/s. See nomercy-media-server#725.
public sealed class SourceStager(
    SourceStagingOptions options,
    ILogger logger,
    string? stagingRoot = null,
    Func<string, bool>? isNetworkPath = null,
    Func<string, long>? freeBytes = null
) : ISourceStager
{
    public const string StagingDirectoryName = "source-staging";

    private readonly string _stagingRoot =
        stagingRoot ?? Path.Combine(StoragePaths.TranscodeRoot, StagingDirectoryName);
    private readonly Func<string, bool> _isNetworkPath = isNetworkPath ?? IsOnNetwork;
    private readonly Func<string, long> _freeBytes = freeBytes ?? FreeBytesOf;

    public async Task<LocalPathLease?> TryStageAsync(
        string localPath,
        CancellationToken ct,
        CancellationToken hostStopping = default,
        bool keepAfterDispose = false
    )
    {
        if (!options.Enabled || !_isNetworkPath(localPath))
            return null;

        long size;
        DateTime writeTimeUtc;
        try
        {
            FileInfo info = new(fileName: localPath);
            size = info.Length;
            writeTimeUtc = info.LastWriteTimeUtc;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                exception: ex,
                message: "Source not staged locally, cannot read its size: {Input}",
                args: localPath
            );
            return null;
        }

        // Same path, length and write time on every run: the resume marker hashes
        // the -i path and stamp, so a resumed encode must see the identical copy.
        string stagedPath = Path.Combine(
            _stagingRoot,
            $"{StableName(localPath, size, writeTimeUtc)}{Path.GetExtension(path: localPath)}"
        );
        LocalPathLease LeaseFor() =>
            new(
                path: stagedPath,
                onDispose: () =>
                {
                    if (!keepAfterDispose && !hostStopping.IsCancellationRequested)
                        TryDelete(path: stagedPath);
                    return ValueTask.CompletedTask;
                }
            );

        FileInfo existing = new(fileName: stagedPath);
        if (existing.Exists && existing.Length == size && existing.LastWriteTimeUtc == writeTimeUtc)
        {
            logger.LogInformation(
                message: "Reusing staged source copy from an earlier run [{Input}]",
                args: localPath
            );
            return LeaseFor();
        }

        long free = _freeBytes(_stagingRoot);
        long needed = size + options.FreeSpaceMarginBytes;
        if (free < needed)
        {
            logger.LogInformation(
                message: "Source not staged locally, not enough free space on the transcode disk: "
                    + "{FreeMB} MB free, {NeededMB} MB needed ({SizeMB} MB source + {MarginMB} MB margin) [{Input}]",
                args:
                [
                    free / 1_000_000,
                    needed / 1_000_000,
                    size / 1_000_000,
                    options.FreeSpaceMarginBytes / 1_000_000,
                    localPath,
                ]
            );
            return null;
        }

        Directory.CreateDirectory(path: _stagingRoot);
        string partialPath = stagedPath + ".partial";
        TryDelete(path: partialPath);
        TryDelete(path: stagedPath);

        Stopwatch watch = Stopwatch.StartNew();
        try
        {
            await CopyParallelAsync(source: localPath, target: partialPath, size: size, ct: ct);
            File.SetLastWriteTimeUtc(path: partialPath, lastWriteTimeUtc: writeTimeUtc);
            File.Move(sourceFileName: partialPath, destFileName: stagedPath);
        }
        catch (OperationCanceledException)
        {
            TryDelete(path: partialPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(path: partialPath);
            logger.LogWarning(
                exception: ex,
                message: "Source not staged locally, the copy failed; encoding reads the share: {Input}",
                args: localPath
            );
            return null;
        }
        watch.Stop();

        double seconds = watch.Elapsed.TotalSeconds;
        double megaBytesPerSecond = (seconds > 0) switch
        {
            true => size / 1_000_000.0 / seconds,
            false => 0,
        };
        logger.LogInformation(
            message: "Staged source for encoding: {MB:F0} MB in {Seconds:F1}s ({Rate:F0} MB/s, "
                + "{Readers} readers) before ffmpeg start [{Input}]",
            args:
            [
                size / 1_000_000.0,
                seconds,
                megaBytesPerSecond,
                options.ParallelReaders,
                localPath,
            ]
        );

        return LeaseFor();
    }

    public void Release(string localPath)
    {
        try
        {
            FileInfo info = new(fileName: localPath);
            TryDelete(
                path: Path.Combine(
                    _stagingRoot,
                    $"{StableName(localPath, info.Length, info.LastWriteTimeUtc)}{Path.GetExtension(path: localPath)}"
                )
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                exception: ex,
                message: "Could not release the staged copy of {Input}",
                args: localPath
            );
        }
    }

    /// <summary>Removes staging entries created longer ago than <paramref name="maxAge"/>.</summary>
    public static void SweepStale(string stagingRoot, TimeSpan maxAge, ILogger logger)
    {
        if (!Directory.Exists(path: stagingRoot))
            return;
        DateTime cutoff = DateTime.UtcNow - maxAge;
        foreach (string file in Directory.EnumerateFiles(path: stagingRoot))
        {
            if (File.GetCreationTimeUtc(path: file) >= cutoff)
                continue;
            TryDelete(path: file);
            logger.LogInformation(message: "Removed stale staged source copy {File}", args: file);
        }
    }

    private static string StableName(string path, long size, DateTime writeTimeUtc)
    {
        string key = $"{Path.GetFullPath(path: path)}|{size}|{writeTimeUtc.Ticks}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
    }

    private async Task CopyParallelAsync(
        string source,
        string target,
        long size,
        CancellationToken ct
    )
    {
        int block = Math.Max(val1: 4096, val2: options.BlockSizeBytes);
        int readers = Math.Max(val1: 1, val2: options.ParallelReaders);
        long blocks = (size + block - 1) / block;
        long next = -1;

        using Microsoft.Win32.SafeHandles.SafeFileHandle input = File.OpenHandle(
            path: source,
            mode: FileMode.Open,
            access: FileAccess.Read,
            share: FileShare.ReadWrite | FileShare.Delete,
            options: FileOptions.Asynchronous
        );
        using Microsoft.Win32.SafeHandles.SafeFileHandle output = File.OpenHandle(
            path: target,
            mode: FileMode.CreateNew,
            access: FileAccess.Write,
            share: FileShare.None,
            options: FileOptions.Asynchronous,
            preallocationSize: size
        );

        async Task Reader()
        {
            byte[] buffer = new byte[block];
            while (true)
            {
                long index = Interlocked.Increment(ref next);
                if (index >= blocks)
                    return;
                long offset = index * block;
                int want = (int)Math.Min(val1: block, val2: size - offset);
                int done = 0;
                while (done < want)
                {
                    int read = await RandomAccess.ReadAsync(
                        handle: input,
                        buffer: buffer.AsMemory(start: done, length: want - done),
                        fileOffset: offset + done,
                        cancellationToken: ct
                    );
                    if (read == 0)
                        throw new EndOfStreamException(
                            message: $"Source ended at {offset + done} of {size} bytes."
                        );
                    done += read;
                }
                await RandomAccess.WriteAsync(
                    handle: output,
                    buffer: buffer.AsMemory(start: 0, length: want),
                    fileOffset: offset,
                    cancellationToken: ct
                );
            }
        }

        await Task.WhenAll(
            tasks: Enumerable.Range(start: 0, count: readers).Select(_ => Task.Run(Reader, ct))
        );
    }

    private static bool IsOnNetwork(string path)
    {
        try
        {
            string full = Path.GetFullPath(path: path);
            if (full.StartsWith(@"\\?\", StringComparison.Ordinal))
                return full.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase);
            if (full.StartsWith(@"\\", StringComparison.Ordinal))
                return true;
            string? root = Path.GetPathRoot(path: full);
            return !string.IsNullOrEmpty(root)
                && new DriveInfo(driveName: root).DriveType == DriveType.Network;
        }
        catch
        {
            return false;
        }
    }

    private static long FreeBytesOf(string path)
    {
        try
        {
            string? root = Path.GetPathRoot(path: Path.GetFullPath(path: path));
            return string.IsNullOrEmpty(root) switch
            {
                true => 0,
                false => new DriveInfo(driveName: root).AvailableFreeSpace,
            };
        }
        catch
        {
            return 0;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path: path);
        }
        catch
        {
            // the transcode-root orphan sweep removes what is left
        }
    }
}
