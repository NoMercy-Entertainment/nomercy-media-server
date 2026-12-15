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

using Microsoft.Extensions.Hosting;
using NoMercy.Api.DTOs.Management;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Encoder.Hardware;
using NoMercy.Monitoring;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Dashboard.Actions;
using SystemInfo = NoMercy.NmSystem.Information.Info;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The server facts the system and home pages show; it reads the same sources as the old server routes.</summary>
public sealed class ServerStatusSource(
    IServerConfigurationRepository serverConfiguration,
    ILibraryRepository libraryRepository,
    ResourceMonitor resourceMonitor,
    IServerWorkloadReader workload,
    IHardwareBenchmark benchmark,
    IHostApplicationLifetime lifetime,
    IServerRestarter restarter
) : IServerStatus
{
    public async Task<ServerFacts> Info(CancellationToken ct) =>
        new(
            await serverConfiguration.GetServerNameAsync(),
            SystemInfo.CpuNames,
            SystemInfo.GpuNames,
            $"{SystemInfo.Platform.ToTitleCase()} {SystemInfo.OsVersion}",
            SystemInfo.Architecture,
            Software.GetReleaseVersion(),
            SystemInfo.StartTime,
            await libraryRepository.HasCompletedSetupAsync()
        );

    public ResourceFacts Resources()
    {
        Resource read = resourceMonitor.Monitor();

        return new(
            read.Cpu.Total,
            read.Memory.Use,
            read.Memory.Available,
            read.Memory.Total,
            [
                .. read.Gpu.Select(gpu => new GpuFact(
                    gpu.Name,
                    gpu.Core,
                    gpu.Memory,
                    gpu.Encode,
                    gpu.Decode,
                    gpu.Power
                )),
            ],
            [
                .. StorageMonitor
                    .Main()
                    .Select(disk => new DiskFact(disk.Name, disk.Total, disk.Available)),
            ]
        );
    }

    public WorkloadFacts Workload()
    {
        ManagementActivityDto read = workload.Read();
        return new(read.ActiveStreams, read.ActiveEncodes, read.CanInterruptSafely);
    }

    public BenchmarkFacts Benchmark()
    {
        SpeedIndex index = benchmark.GetCachedIndex();
        BenchmarkProgress? progress = benchmark.CurrentProgress;

        return new(
            [.. index.Measurements.Select(Fact)],
            benchmark.NeedsRecalibration(),
            benchmark.IsRunning,
            progress?.PercentComplete,
            progress?.Stage
        );
    }

    public async Task<WriteResult<int>> RunBenchmark(CancellationToken ct)
    {
        SpeedIndex result = await benchmark.CalibrateAsync(ct);
        return WriteResult<int>.Done(result.Measurements.Count, "Benchmark complete");
    }

    public WriteResult<bool> Shutdown()
    {
        lifetime.StopApplication();
        return WriteResult<bool>.Done(true, "Done");
    }

    public WriteResult<Action> BeginRestart()
    {
        ServerRestartOutcome outcome = restarter.Begin();
        if (outcome.Error is not null)
            return WriteResult<Action>.Refused(
                WriteStatus.Failed,
                $"The server could not restart and keeps running: {outcome.Error}"
            );

        return WriteResult<Action>.Done(() => restarter.Complete(outcome), "Restarting");
    }

    private static BenchmarkFact Fact(KeyValuePair<SpeedKey, SpeedMeasurement> pair) =>
        new(
            pair.Key.Codec.ToString(),
            pair.Key.Encoder,
            pair.Key.Width,
            pair.Key.DeviceName,
            pair.Value.Fps,
            pair.Value.SpeedMultiplier,
            pair.Value.MeasuredAt
        );
}
