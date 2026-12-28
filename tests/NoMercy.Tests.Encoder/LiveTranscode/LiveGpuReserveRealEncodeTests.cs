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
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Resources;
using NoMercy.Tests.Encoder.Integration;

namespace NoMercy.Tests.Encoder.LiveTranscode;

/// <summary>
/// #646 on a real GPU: a queue encode holds the only slot with a running NVENC process, and
/// a live lease still gets the reserved slot at once and encodes on the same GPU.
/// </summary>
[Trait("Category", "Integration")]
public class LiveGpuReserveRealEncodeTests
{
    private static readonly TimeSpan LeaseDeadline = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan EncodeDeadline = TimeSpan.FromSeconds(60);

    [SkippableFact]
    public async Task LiveEncode_WhileAQueueEncodeHoldsTheOnlyGpuSlot_RunsOnTheSameGpu()
    {
        string? ffmpeg = NoMercyFfmpegProbe.ResolveFfmpegPath();
        Skip.If(ffmpeg is null, "nomercy-ffmpeg is not installed");
        Skip.IfNot(await CanEncodeWithNvenc(ffmpeg!), "no NVENC device that answers in time");

        ResourceBudget budget = new(
            [new GpuDevice(GpuVendor.Nvidia, "GPU", 8192, 1, [VideoCodecType.H264])],
            cpuCores: 8
        );
        ResourceLease queueLease = budget.Acquire(new ResourceRequirement("GPU", 1, 0));
        using Process queueEncode = StartNvenc(ffmpeg!, seconds: 20);

        ResourceLease liveLease = await budget
            .AcquireAsync(new ResourceRequirement("GPU", 1, 2, Interactive: true))
            .WaitAsync(LeaseDeadline);
        Process live = StartNvenc(ffmpeg!, seconds: 2);
        await live.WaitForExitAsync().WaitAsync(EncodeDeadline);

        bool queueEncodeStillRunning = !queueEncode.HasExited;
        int liveExit = live.ExitCode;
        live.Dispose();
        budget.Release(liveLease);
        queueEncode.Kill(entireProcessTree: true);
        budget.Release(queueLease);

        Assert.True(queueEncodeStillRunning, "the queue encode must still hold the GPU");
        Assert.Equal(0, liveExit);
    }

    private static async Task<bool> CanEncodeWithNvenc(string ffmpeg)
    {
        using Process probe = StartNvenc(ffmpeg, seconds: 1);
        try
        {
            await probe.WaitForExitAsync().WaitAsync(EncodeDeadline);
        }
        catch (TimeoutException)
        {
            probe.Kill(entireProcessTree: true);
            return false;
        }

        return probe.ExitCode == 0;
    }

    private static Process StartNvenc(string ffmpeg, int seconds)
    {
        ProcessStartInfo info = new(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (
            string argument in (string[])
                [
                    "-hide_banner",
                    "-loglevel",
                    "error",
                    "-f",
                    "lavfi",
                    "-i",
                    $"testsrc2=duration={seconds}:size=1280x720:rate=30",
                    "-c:v",
                    "h264_nvenc",
                    "-f",
                    "null",
                    "-",
                ]
        )
            info.ArgumentList.Add(argument);

        Process process = Process.Start(info)!;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }
}
