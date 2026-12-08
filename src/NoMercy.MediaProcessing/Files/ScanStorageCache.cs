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
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Files;

// Answers a repeated read from memory while a scan stores one title folder; on a NAS
// each ask is a round trip. Any write clears it. Never used for the delete guards,
// which must see the share as it is now.
internal sealed class ScanStorageCache(IStorage inner) : IStorage
{
    private readonly ConcurrentDictionary<string, object> _answers = new();

    private T Remember<T>(string key, Func<T> read)
    {
        if (_answers.TryGetValue(key, out object? known))
            return (T)known;

        T value = read();
        _answers[key] = value!;
        return value;
    }

    private async Task<T> RememberAsync<T>(string key, Func<Task<T>> read)
    {
        if (_answers.TryGetValue(key, out object? known))
            return (T)known;

        T value = await read();
        _answers[key] = value!;
        return value;
    }

    private void Changed() => _answers.Clear();

    private async Task Changed(Task change)
    {
        await change;
        Changed();
    }

    public IStorageDriver Driver => inner.Driver;

    public bool Exists(string path) => Remember($"exists|{path}", () => inner.Exists(path));

    public Task<bool> ExistsAsync(string path, CancellationToken ct) =>
        RememberAsync($"exists|{path}", () => inner.ExistsAsync(path, ct));

    public long Size(string path) => Remember($"size|{path}", () => inner.Size(path));

    public Task<long> SizeAsync(string path, CancellationToken ct) =>
        RememberAsync($"size|{path}", () => inner.SizeAsync(path, ct));

    public long SizeOrZero(string path) =>
        Remember($"sizeOrZero|{path}", () => inner.SizeOrZero(path));

    public DateTimeOffset LastModified(string path) =>
        Remember($"modified|{path}", () => inner.LastModified(path));

    public Task<DateTimeOffset> LastModifiedAsync(string path, CancellationToken ct) =>
        RememberAsync($"modified|{path}", () => inner.LastModifiedAsync(path, ct));

    public IReadOnlyList<StorageEntry> List(string path, string? pattern, bool recursive) =>
        Remember($"list|{path}|{pattern}|{recursive}", () => inner.List(path, pattern, recursive));

    public Task<string> ReadAllTextAsync(string path, CancellationToken ct) =>
        RememberAsync($"text|{path}", () => inner.ReadAllTextAsync(path, ct));

    public IAsyncEnumerable<StorageEntry> ListAsync(
        string path,
        string? pattern,
        bool recursive,
        CancellationToken ct
    ) => inner.ListAsync(path, pattern, recursive, ct);

    public Task<byte[]> ReadAsync(string path, CancellationToken ct) => inner.ReadAsync(path, ct);

    public byte[] Read(string path) => inner.Read(path);

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct) =>
        inner.OpenReadAsync(path, ct);

    public Stream OpenRead(string path) => inner.OpenRead(path);

    public Task<string> HashAsync(string path, string algorithm, CancellationToken ct) =>
        inner.HashAsync(path, algorithm, ct);

    public Task<LocalPathLease> AcquireLocalPathAsync(string path, CancellationToken ct) =>
        inner.AcquireLocalPathAsync(path, ct);

    public LocalPathLease AcquireLocalPath(string path) => inner.AcquireLocalPath(path);

    public Task WriteAsync(string path, byte[] bytes, CancellationToken ct) =>
        Changed(inner.WriteAsync(path, bytes, ct));

    public void Write(string path, byte[] bytes)
    {
        inner.Write(path, bytes);
        Changed();
    }

    public Task WriteAllTextAsync(string path, string contents, CancellationToken ct) =>
        Changed(inner.WriteAllTextAsync(path, contents, ct));

    public Task<Stream> OpenWriteAsync(string path, bool overwrite, CancellationToken ct)
    {
        Changed();
        return inner.OpenWriteAsync(path, overwrite, ct);
    }

    public Stream OpenWrite(string path, bool overwrite)
    {
        Changed();
        return inner.OpenWrite(path, overwrite);
    }

    public Task DeleteAsync(string path, CancellationToken ct) =>
        Changed(inner.DeleteAsync(path, ct));

    public void Delete(string path)
    {
        inner.Delete(path);
        Changed();
    }

    public Task DeleteDirectoryAsync(string path, bool recursive, CancellationToken ct) =>
        Changed(inner.DeleteDirectoryAsync(path, recursive, ct));

    public void DeleteDirectory(string path, bool recursive)
    {
        inner.DeleteDirectory(path, recursive);
        Changed();
    }

    public Task CreateDirectoryAsync(string path, CancellationToken ct) =>
        Changed(inner.CreateDirectoryAsync(path, ct));

    public void CreateDirectory(string path)
    {
        inner.CreateDirectory(path);
        Changed();
    }

    public Task MoveAsync(string from, string to, CancellationToken ct) =>
        Changed(inner.MoveAsync(from, to, ct));

    public void Move(string from, string to)
    {
        inner.Move(from, to);
        Changed();
    }

    public Task CopyAsync(string from, string to, CancellationToken ct) =>
        Changed(inner.CopyAsync(from, to, ct));

    public void Copy(string from, string to)
    {
        inner.Copy(from, to);
        Changed();
    }

    public Task MoveDirectoryAsync(string from, string to, CancellationToken ct) =>
        Changed(inner.MoveDirectoryAsync(from, to, ct));

    public void MoveDirectory(string from, string to)
    {
        inner.MoveDirectory(from, to);
        Changed();
    }

    public bool TryMarkSparse(string path)
    {
        Changed();
        return inner.TryMarkSparse(path);
    }

    public bool TryTouch(string path)
    {
        Changed();
        return inner.TryTouch(path);
    }
}
