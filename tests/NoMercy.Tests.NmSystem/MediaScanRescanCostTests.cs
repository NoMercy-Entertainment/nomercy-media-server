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
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.FFProbe;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Tests.NmSystem;

/// <summary>
/// A rescan of an unchanged library reads each file once and does not probe it
/// again while its size and date stay the same (#735). On a NAS every storage
/// call is a round trip, so each extra stat per file adds up over thousands of files.
/// </summary>
[Trait("Category", "Unit")]
public sealed class MediaScanRescanCostTests : IDisposable
{
    private const string FileName = "A.Movie.2020.mkv";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "nm_scan_rescan_cost_" + Guid.NewGuid().ToString("N")
    );

    private string FilePath => Path.Combine(_root, FileName);

    public MediaScanRescanCostTests()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(FilePath, [1, 2, 3]);
    }

    public class CountingDriver : DispatchProxy
    {
        public IStorageDriver Inner { get; set; } = null!;
        public ConcurrentDictionary<string, int> Calls { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            string path = args is { Length: > 0 } ? args[0] as string ?? "" : "";
            Calls.AddOrUpdate($"{targetMethod!.Name}|{Path.GetFileName(path)}", 1, (_, n) => n + 1);
            return targetMethod.Invoke(Inner, args);
        }
    }

    private static (IStorageDriver Driver, CountingDriver Counter) Counting()
    {
        IStorageDriver driver = DispatchProxy.Create<IStorageDriver, CountingDriver>();
        CountingDriver counter = (CountingDriver)(object)driver;
        counter.Inner = new LocalStorageDriver();
        return (driver, counter);
    }

    [Fact]
    public async Task A_scan_reads_each_file_size_and_date_once()
    {
        (IStorageDriver driver, CountingDriver counter) = Counting();

        await using MediaScan mediaScan = new(driver);
        await mediaScan
            .EnableFileListing()
            .DisableRegexFilter()
            .FilterByMediaType("video")
            .Process(_root, 0);

        int Count(string method) => counter.Calls.GetValueOrDefault($"{method}|{FileName}");
        int statCalls =
            Count("GetFileSize")
            + Count("GetLastWriteTimeUtc")
            + Count("GetCreationTimeUtc")
            + Count("GetLastAccessTimeUtc");
        statCalls.Should().Be(2, "size and date are each read once, and nothing else is read");
    }

    private async Task<int> ScanCountingProbes(ProbeMemory memory, IStorageDriver driver)
    {
        int probes = 0;
        await using MediaScan mediaScan = new(driver);
        mediaScan.ProbeRun = (_, _) =>
        {
            Interlocked.Increment(ref probes);
            return Task.FromResult(new FfProbeData());
        };
        await mediaScan
            .UseProbeMemory(memory)
            .EnableFileListing()
            .DisableRegexFilter()
            .FilterByMediaType("video")
            .Process(_root, 0);
        return probes;
    }

    [Fact]
    public async Task A_rescan_of_an_unchanged_file_does_not_probe_it_again()
    {
        ProbeMemory memory = new();
        IStorageDriver driver = new LocalStorageDriver();

        (await ScanCountingProbes(memory, driver)).Should().Be(1);
        (await ScanCountingProbes(memory, driver)).Should().Be(0);
    }

    [Fact]
    public async Task A_changed_file_is_probed_again()
    {
        ProbeMemory memory = new();
        IStorageDriver driver = new LocalStorageDriver();

        (await ScanCountingProbes(memory, driver)).Should().Be(1);
        File.WriteAllBytes(FilePath, [1, 2, 3, 4, 5]);

        (await ScanCountingProbes(memory, driver)).Should().Be(1);
    }

    [Fact]
    public async Task A_file_with_a_new_date_is_probed_again()
    {
        ProbeMemory memory = new();
        IStorageDriver driver = new LocalStorageDriver();

        (await ScanCountingProbes(memory, driver)).Should().Be(1);
        File.SetLastWriteTimeUtc(FilePath, DateTime.UtcNow.AddDays(-3));

        (await ScanCountingProbes(memory, driver)).Should().Be(1);
    }

    [Fact]
    public async Task A_failed_probe_is_tried_again()
    {
        ProbeMemory memory = new();
        int probes = 0;
        for (int run = 0; run < 2; run++)
        {
            await using MediaScan mediaScan = new(new LocalStorageDriver());
            mediaScan.ProbeRun = (_, _) =>
            {
                probes++;
                FfProbeData failed = new() { ErrorData = ["cannot open"] };
                return Task.FromResult(failed);
            };
            await mediaScan
                .UseProbeMemory(memory)
                .EnableFileListing()
                .DisableRegexFilter()
                .FilterByMediaType("video")
                .Process(_root, 0);
        }

        probes.Should().Be(2);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
