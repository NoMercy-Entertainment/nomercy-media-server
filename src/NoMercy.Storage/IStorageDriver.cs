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

namespace NoMercy.Storage;

/// <summary>
/// Low-level filesystem primitives that <see cref="LocalStorage"/>
/// depends on. Default implementation
/// <see cref="LocalStorageDriver"/> wraps <see cref="System.IO"/>;
/// tests inject a fake to exercise <see cref="LocalStorage"/>
/// contracts without touching real disk.
/// </summary>
public interface IStorageDriver
{
    /// <summary>
    /// Human-readable backend label ("Local", "NFS", "S3", "WebDAV") for user-facing
    /// status text. Defaults to the concrete type name so new/test drivers need no
    /// change; real drivers override with a clean label.
    /// </summary>
    string BackendLabel => GetType().Name;

    bool FileExists(string path);
    bool DirectoryExists(string path);
    void CreateDirectory(string path);
    void DeleteFile(string path);
    void DeleteDirectory(string path, bool recursive);
    long GetFileSize(string path);
    DateTime GetLastWriteTimeUtc(string path);

    DateTime GetCreationTimeUtc(string path);

    DateTime GetLastAccessTimeUtc(string path);
    Stream OpenRead(string path);
    Stream OpenWrite(string path, bool overwrite);
    void MoveFile(string source, string destination);
    void CopyFile(string source, string destination, bool overwrite);

    /// <summary>
    /// Returns entries as driver-relative paths in the same form that
    /// <see cref="FileExists"/> and <see cref="DirectoryExists"/> accept on this driver.
    /// Implementations MUST NOT include the driver-configured prefix / base URL / mount root.
    /// </summary>
    IEnumerable<string> EnumerateFileSystemEntries(
        string directory,
        string searchPattern,
        SearchOption option
    );

    /// <summary>
    /// Returns matching entries with size, last-modified, and is-directory in
    /// a single round trip when the driver can do it (S3 ListObjectsV2, etc.).
    /// Default implementation falls back to <see cref="EnumerateFileSystemEntries"/>
    /// + N×GetFileSize/GetLastWriteTimeUtc/DirectoryExists, which is what
    /// <see cref="Remote.RemoteStorage"/>.List used to do unconditionally —
    /// fine for libnfs but pathological for HTTP backends.
    /// </summary>
    IEnumerable<StorageEntryInfo> EnumerateEntries(
        string directory,
        string searchPattern,
        SearchOption option
    )
    {
        foreach (string entry in EnumerateFileSystemEntries(directory, searchPattern, option))
        {
            bool isDir = DirectoryExists(entry);
            long size = isDir switch
            {
                true => 0L,
                false => GetFileSize(entry),
            };
            DateTime utc = GetLastWriteTimeUtc(entry);
            yield return new(entry, isDir, size, utc);
        }
    }

    /// <summary>
    /// Returns the canonical (absolute, normalized) path. Pure string
    /// transformation — does not touch the filesystem.
    /// </summary>
    string GetFullPath(string path);

    /// <summary>
    /// If <paramref name="path"/> exists and is a symlink, returns the
    /// canonicalized real target. Returns null when the path is not a
    /// symlink, does not exist, or cannot be resolved.
    /// </summary>
    string? ResolveLinkTarget(string path);

    /// <summary>
    /// Returns true when <paramref name="path"/> is flagged as hidden
    /// or system by the driver. Used by browse/picker code to skip
    /// OS-managed entries (Windows Hidden/System attributes, etc.).
    /// Returns false when the path does not exist or cannot be queried.
    /// </summary>
    bool IsHidden(string path);

    void MoveDirectory(string source, string destination);

    /// <summary>
    /// Opens a read stream that is safe for concurrent bulk-copy use.
    /// The default implementation delegates to <see cref="OpenRead"/>; drivers
    /// that manage shared protocol state (e.g. NFS seqid) override this to
    /// return a stream backed by a dedicated, short-lived connection.
    /// </summary>
    Stream OpenReadIsolated(string path) => OpenRead(path);

    /// <summary>
    /// Materializes <paramref name="path"/> as a real local file path that
    /// can be passed to a child process (ffprobe, fpcalc, whisper, etc.).
    /// Local drivers return the path as-is; remote drivers stage to a temp
    /// file via <see cref="OpenReadIsolated"/> and clean it up on dispose.
    /// </summary>
    async Task<LocalPathLease> AcquireLocalPathAsync(string path, CancellationToken ct)
    {
        Directory.CreateDirectory(StoragePaths.TempRoot);
        string tmp = Path.Combine(
            StoragePaths.TempRoot,
            $"nomercy-probe-{Guid.NewGuid():N}{Path.GetExtension(path)}"
        );

        try
        {
            await using (Stream src = OpenReadIsolated(path))
            await using (
                FileStream dst = new(tmp, FileMode.Create, FileAccess.Write, FileShare.None)
            )
                await src.CopyToAsync(dst, ct);
        }
        catch
        {
            try
            {
                if (File.Exists(tmp))
                    File.Delete(tmp);
            }
            catch
            {
                // best-effort cleanup
            }
            throw;
        }

        return new(
            tmp,
            () =>
            {
                try
                {
                    if (File.Exists(tmp))
                        File.Delete(tmp);
                }
                catch
                {
                    // best-effort cleanup
                }
                return ValueTask.CompletedTask;
            }
        );
    }

    /// <summary>
    /// Optionally return a time-limited presigned URL the client can fetch
    /// directly from the backend, bypassing the server. Drivers that don't
    /// support this (local, nfs, webdav by default) return null and the
    /// middleware falls back to streaming through the server.
    /// TTL is clamped to [60s, 24h] by the implementing driver.
    /// </summary>
    Task<Uri?> TryGetPresignedUrlAsync(string path, TimeSpan ttl, CancellationToken ct) =>
        Task.FromResult<Uri?>(null);

    /// <summary>
    /// Marks an existing file sparse, so the file system reserves space only
    /// for the parts that are written. Best effort: true when the flag was
    /// set, false when this backend has nothing to set or the file system
    /// refused. Only the local driver on Windows does anything; elsewhere
    /// files are sparse already or the backend is not a local disk.
    /// </summary>
    bool TryMarkSparse(string path) => false;

    /// <summary>Sets a file's last-write time to now (atime is unreliable). False when missing or not local.</summary>
    bool TryTouch(string path) => false;

    /// <summary>
    /// Limits a file to its owner (0600) or a folder to its owner (0700), for data
    /// such as backups that hold credentials. Best effort: true when the mode was
    /// set, false where there is nothing to set. Only the local driver on Linux
    /// and macOS does anything; on Windows the per-user profile ACL already applies.
    /// </summary>
    bool TryRestrictToOwner(string path) => false;

    /// <summary>
    /// The Unix mode of a file or folder. Null on Windows, for a backend without
    /// modes, and for a path that does not exist.
    /// </summary>
    UnixFileMode? TryGetUnixMode(string path) => null;

    /// <summary>Sets the Unix mode of a file or folder; false where nothing was set.</summary>
    bool TrySetUnixMode(string path, UnixFileMode mode) => false;

    /// <summary>
    /// Moves <paramref name="source"/> over <paramref name="destination"/>, which
    /// may exist. The local driver does this in one rename, so a reader sees the
    /// old file or the new one, never neither. This default deletes first, which
    /// leaves a moment without the file.
    /// </summary>
    void ReplaceFile(string source, string destination)
    {
        if (FileExists(destination))
            DeleteFile(destination);
        MoveFile(source, destination);
    }

    /// <summary>
    /// Path separator the driver speaks. Local on Windows is '\\'; remote
    /// drivers (NFS / S3 / R2 / WebDAV) all use '/' regardless of host OS.
    /// Callers building paths for storage operations should use this instead
    /// of <see cref="Path.DirectorySeparatorChar"/>.
    /// </summary>
    char DirectorySeparator => '/';

    /// <summary>
    /// Joins a parent path and a child segment using the driver's
    /// <see cref="DirectorySeparator"/>. Trims redundant separators on both
    /// sides so the result is canonical. Replaces every storage-path
    /// <c>Path.Combine</c> in the codebase.
    /// </summary>
    string CombinePath(string parent, params string[] segments)
    {
        char sep = DirectorySeparator;

        // Normalize the parent first
        string result = string.IsNullOrEmpty(parent) switch
        {
            true => "",
            false => parent.TrimEnd('/', '\\'),
        };

        foreach (string seg in segments)
        {
            if (string.IsNullOrEmpty(seg))
                continue;

            string trimmed = seg.Trim('/', '\\');

            if (string.IsNullOrEmpty(result))
                result = trimmed;
            else
                result = $"{result}{sep}{trimmed}";
        }

        return result;
    }
}
