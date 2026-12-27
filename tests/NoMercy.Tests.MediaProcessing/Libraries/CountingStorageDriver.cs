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
using System.Reflection;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>A real storage driver that records the round trips a NAS would see.</summary>
public class CountingStorageDriver : DispatchProxy
{
    private IStorageDriver _inner = null!;

    public ConcurrentQueue<(string Method, string Path)> Calls { get; } = new();

    /// <summary>Runs inside every folder listing, so a test can hold one open.</summary>
    public Action<string>? WhileListing { get; set; }

    public static (IStorageDriver Driver, CountingStorageDriver Counter) Wrap(IStorageDriver inner)
    {
        IStorageDriver proxy = Create<IStorageDriver, CountingStorageDriver>();
        CountingStorageDriver counter = (CountingStorageDriver)(object)proxy;
        counter._inner = inner;
        return (proxy, counter);
    }

    /// <summary>The folders that were listed, relative to <paramref name="root"/>.</summary>
    public List<string> ListedUnder(string root) =>
        [
            .. Calls
                .Where(call => IsListing(call.Method))
                .Select(call => Path.GetRelativePath(root, call.Path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];

    public int FolderTimeReads =>
        Calls.Count(call => call.Method == nameof(IStorageDriver.GetLastWriteTimeUtc));

    private static bool IsListing(string method) =>
        method.StartsWith("Enumerate", StringComparison.Ordinal);

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
            return null;

        if (args is [string path, ..] && targetMethod.Name != nameof(IStorageDriver.GetFullPath))
        {
            Calls.Enqueue((targetMethod.Name, path));
            if (IsListing(targetMethod.Name))
                WhileListing?.Invoke(path);
        }

        try
        {
            return targetMethod.Invoke(_inner, args);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            throw exception.InnerException;
        }
    }
}
