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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What this server is: its name, hardware, system, version and start time.</summary>
public sealed record ServerFacts(
    string Name,
    IReadOnlyList<string> Cpu,
    IReadOnlyList<string> Gpu,
    string Os,
    string Arch,
    string? Version,
    DateTime StartedAt,
    bool SetupComplete
);

public sealed record GpuFact(
    string Name,
    double Core,
    double Memory,
    double Encode,
    double Decode,
    double Power
);

public sealed record DiskFact(string Name, double Total, double Available);

/// <summary>What the machine uses right now, as the resource monitor reads it.</summary>
public sealed record ResourceFacts(
    double CpuTotal,
    double MemoryUse,
    double MemoryAvailable,
    double MemoryTotal,
    IReadOnlyList<GpuFact> Gpus,
    IReadOnlyList<DiskFact> Disks
);

/// <summary>What a stop would interrupt right now.</summary>
public sealed record WorkloadFacts(int ActiveStreams, int ActiveEncodes, bool CanInterruptSafely);

public sealed record BenchmarkFact(
    string Codec,
    string Encoder,
    int Width,
    string? Device,
    double Fps,
    double SpeedMultiplier,
    DateTime MeasuredAt
);

public sealed record BenchmarkFacts(
    IReadOnlyList<BenchmarkFact> Measurements,
    bool NeedsRecalibration,
    bool IsRunning,
    double? PercentComplete,
    string? Stage
);

/// <summary>The facts the system and home pages show, and the two server-wide actions they offer.</summary>
public interface IServerStatus
{
    Task<ServerFacts> Info(CancellationToken ct);

    ResourceFacts Resources();

    WorkloadFacts Workload();

    BenchmarkFacts Benchmark();

    /// <summary>Runs the hardware benchmark; the data is how many measurements it made.</summary>
    Task<WriteResult<int>> RunBenchmark(CancellationToken ct);

    /// <summary>Stops the server.</summary>
    WriteResult<bool> Shutdown();

    /// <summary>Secures the way back; the data stops this server and runs once the answer is sent.</summary>
    WriteResult<Action> BeginRestart();
}
