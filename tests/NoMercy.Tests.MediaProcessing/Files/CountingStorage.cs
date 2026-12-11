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

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// Forwards every call to a real storage and counts the calls that reach the
/// backend, keyed by method and path. Stands in for a slow NAS: each counted
/// call is a round trip there.
/// </summary>
public class CountingStorage : DispatchProxy
{
    private static readonly HashSet<string> CountedMethods =
    [
        nameof(IStorage.Exists),
        nameof(IStorage.List),
        nameof(IStorage.Size),
        nameof(IStorage.SizeOrZero),
        nameof(IStorage.LastModified),
        nameof(IStorage.Read),
        nameof(IStorage.OpenRead),
        nameof(IStorage.ReadAllTextAsync),
        nameof(IStorage.ExistsAsync),
        nameof(IStorage.SizeAsync),
        nameof(IStorage.LastModifiedAsync),
        nameof(IStorage.ReadAsync),
        nameof(IStorage.OpenReadAsync),
    ];

    private IStorage _inner = null!;

    public ConcurrentQueue<string> Calls { get; } = new();

    public static (IStorage Storage, CountingStorage Counter) Wrap(IStorage inner)
    {
        IStorage proxy = Create<IStorage, CountingStorage>();
        CountingStorage counter = (CountingStorage)(object)proxy;
        counter._inner = inner;
        return (proxy, counter);
    }

    /// <summary>Every "Method path" key that was called more than once.</summary>
    public List<string> Repeated() =>
        [
            .. Calls
                .GroupBy(call => call)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key),
        ];

    public int CountOf(string method) =>
        Calls.Count(call => call.StartsWith(method + " ", StringComparison.Ordinal));

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
            return null;

        if (CountedMethods.Contains(targetMethod.Name))
            Calls.Enqueue($"{targetMethod.Name} {string.Join("|", (args ?? []).OfType<string>())}");

        try
        {
            return targetMethod.Invoke(_inner, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }
}
