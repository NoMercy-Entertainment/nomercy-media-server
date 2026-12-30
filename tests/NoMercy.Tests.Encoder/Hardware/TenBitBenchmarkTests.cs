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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Encoder.Startup;

namespace NoMercy.Tests.Encoder.Hardware;

/// <summary>The extra probes that tell how fast this machine makes a 10-bit picture.</summary>
public class TenBitBenchmarkTests
{
    private const string TenBitFilter = "format=yuv420p10le";
    private const int PlainFps = 60;
    private const int TenBitFps = 45;

    private static readonly SpeedKey TenBitHevc = new(
        VideoCodecType.H265,
        "libx265",
        1920,
        DeviceName: null,
        BitDepth: 10
    );

    private readonly List<string> _started = [];

    private HardwareBenchmark MakeBenchmark(
        int plainFps = PlainFps,
        SpeedIndex? cached = null,
        bool isBusy = false
    )
    {
        Mock<IHardwareCapabilities> hardware = new();
        hardware.Setup(capabilities => capabilities.Gpus).Returns([]);
        Mock<ISpeedIndexStore> store = new();
        store.Setup(index => index.Load()).Returns(cached);
        Mock<IEncoderActivityProbe> activity = new();
        activity.Setup(probe => probe.IsBusy).Returns(isBusy);
        return new(
            new(),
            hardware.Object,
            MakeRunner(plainFps),
            store.Object,
            new() { FfmpegPathOverride = "ffmpeg", FfprobePathOverride = "ffprobe" },
            NullLogger<HardwareBenchmark>.Instance,
            activityProbe: activity.Object
        );
    }

    private IProcessRunner MakeRunner(int plainFps)
    {
        Mock<IProcessRunner> runner = new();
        runner
            .Setup(process =>
                process.RunAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    string _,
                    string[] arguments,
                    Action<string>? onStdOut,
                    Action<string>? _,
                    string? _,
                    CancellationToken _
                ) =>
                {
                    string command = string.Join(' ', arguments);
                    _started.Add(command);
                    int fps = command.Contains(TenBitFilter) ? TenBitFps : plainFps;
                    onStdOut?.Invoke($"fps={fps}");
                    onStdOut?.Invoke("progress=end");
                    return Task.FromResult(new ProcessResult(0, "", "", TimeSpan.Zero));
                }
            );
        return runner.Object;
    }

    private List<string> TenBitProbes() =>
        [.. _started.Where(command => command.Contains(TenBitFilter))];

    [Fact]
    public async Task CalibrateAsync_HevcAndAv1InTime_MeasuresThemInTenBitToo()
    {
        SpeedIndex index = await MakeBenchmark().CalibrateAsync(CancellationToken.None);

        SpeedIndex tenBit = index with { BitDepth = 10 };
        // 60 and 45 frames per second of a 30 frames per second source.
        index.GetSpeedMultiplier(VideoCodecType.H265, "libx265", 1920, null).Should().Be(2);
        tenBit.GetSpeedMultiplier(VideoCodecType.H265, "libx265", 1920, null).Should().Be(1.5);
        tenBit.GetSpeedMultiplier(VideoCodecType.Av1, "libsvtav1", 1920, null).Should().Be(1.5);
        tenBit.GetSpeed(VideoCodecType.H264, "libx264", 1920, null).Should().BeNull();
    }

    [Fact]
    public async Task CalibrateAsync_TenBitProbe_MakesThePictureOfALiveTargetInHalfTheFrames()
    {
        await MakeBenchmark().CalibrateAsync(CancellationToken.None);

        TenBitProbes()
            .Should()
            .ContainSingle(command =>
                command.Contains("libx265") && command.Contains("size=1920x1080")
            )
            .Which.Should()
            .ContainAll("-vf format=yuv420p10le", "-profile:v main10", "-frames:v 150");
        _started
            .Should()
            .Contain(command => command.Contains("libx265") && command.Contains("-frames:v 300"));
    }

    [Fact]
    public async Task CalibrateAsync_TooSlowInEightBit_StartsNoTenBitProbeAndDropsTheOldReading()
    {
        SpeedIndex cached = new(new() { [TenBitHevc] = new(40, 1.33, DateTime.UnixEpoch) });

        SpeedIndex index = await MakeBenchmark(plainFps: 30, cached)
            .CalibrateAsync(CancellationToken.None);

        _started.Should().NotBeEmpty();
        TenBitProbes().Should().BeEmpty();
        index.Measurements.Should().NotContainKey(TenBitHevc);
    }

    [Fact]
    public async Task CalibrateAsync_SomeoneWatches_StartsNoTenBitProbeAndKeepsTheOldReading()
    {
        SpeedIndex cached = new(new() { [TenBitHevc] = new(40, 1.33, DateTime.UnixEpoch) });

        SpeedIndex index = await MakeBenchmark(cached: cached, isBusy: true)
            .CalibrateAsync(CancellationToken.None);

        TenBitProbes().Should().BeEmpty();
        index.Measurements[TenBitHevc].Fps.Should().Be(40);
        // 4 sizes each of libx265 and libsvtav1.
        index.Skipped.Should().HaveCount(8).And.Contain(TenBitHevc);
    }

    [Fact]
    public async Task MeasureSkippedAsync_OneSizeWasLeftOut_MeasuresOnlyThatSize()
    {
        SpeedKey plainHevc = TenBitHevc with { BitDepth = 8 };
        SpeedIndex cached = new(new() { [plainHevc] = new(60, 2, DateTime.UnixEpoch) })
        {
            Skipped = [TenBitHevc],
        };
        HardwareBenchmark benchmark = MakeBenchmark(cached: cached);
        benchmark.HasSkippedSizes.Should().BeTrue();

        SpeedIndex index = await benchmark.MeasureSkippedAsync(CancellationToken.None);

        _started
            .Should()
            .ContainSingle()
            .Which.Should()
            .ContainAll("libx265", "size=1920x1080", TenBitFilter);
        index.Measurements[TenBitHevc].Fps.Should().Be(TenBitFps);
        index.Measurements[plainHevc].Fps.Should().Be(60);
        benchmark.HasSkippedSizes.Should().BeFalse();
    }

    [Fact]
    public void NeedsRecalibration_MeasuredBeforeTenBitWasKnown_ReturnsTrue()
    {
        Mock<ISpeedIndexStore> store = new();
        store
            .Setup(index => index.Load())
            .Returns(
                new SpeedIndex(
                    new() { [TenBitHevc with { BitDepth = 8 }] = new(60, 2, DateTime.UtcNow) }
                )
            );
        store.Setup(index => index.LastCalibratedAt).Returns(DateTime.UtcNow);
        store.Setup(index => index.LoadedSchemaVersion).Returns(2);
        HardwareBenchmark benchmark = new(
            new(),
            new Mock<IHardwareCapabilities>().Object,
            new Mock<IProcessRunner>().Object,
            store.Object,
            new(),
            NullLogger<HardwareBenchmark>.Instance
        );

        benchmark.NeedsRecalibration().Should().BeTrue();
    }
}
