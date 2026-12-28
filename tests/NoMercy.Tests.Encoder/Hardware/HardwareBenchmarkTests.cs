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
using NoMercy.NmSystem.Lifecycle;
using NoMercy.Resources;

namespace NoMercy.Tests.Encoder.Hardware;

public class HardwareBenchmarkTests
{
    // ──────────────────────────────────────────────────────────────────────────
    // BuildCalibrationArguments
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void BuildCalibrationArguments_IncludesLavfiTestSource()
    {
        EncoderInfo encoder = MakeSoftwareH264();

        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(encoder),
            1920,
            1080
        );

        int fIdx = Array.IndexOf(args, "-f");
        args[fIdx + 1].Should().Be("lavfi");

        int iIdx = Array.IndexOf(args, "-i");
        args[iIdx + 1].Should().Contain("testsrc=");
        args[iIdx + 1].Should().Contain("size=1920x1080");
        args[iIdx + 1].Should().Contain("rate=30");
    }

    [Fact]
    public void BuildCalibrationArguments_UsesNullMuxerSoNothingIsWritten()
    {
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(MakeSoftwareH264()),
            1280,
            720
        );

        // Last output should be "-f null -" to discard encoded frames.
        int nullIdx = -1;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-f" && args[i + 1] == "null")
            {
                nullIdx = i;
                break;
            }
        }

        // lavfi input comes first, null output comes second — must find two "-f" occurrences
        int firstF = Array.IndexOf(args, "-f");
        int secondF = Array.IndexOf(args, "-f", firstF + 1);
        secondF.Should().BeGreaterThan(firstF);
        args[secondF + 1].Should().Be("null");
    }

    [Fact]
    public void BuildCalibrationArguments_SelectsMediumPresetForSoftware()
    {
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(MakeSoftwareH264()),
            1280,
            720
        );

        int presetIdx = Array.IndexOf(args, "-preset");
        args[presetIdx + 1].Should().Be("medium");
    }

    [Fact]
    public void BuildCalibrationArguments_SelectsP4PresetForNvenc()
    {
        EncoderInfo nvenc = new(
            FfmpegName: "h264_nvenc",
            RequiredVendor: GpuVendor.Nvidia,
            Presets: ["p1", "p2", "p3", "p4", "p5", "p6", "p7"],
            Profiles: ["high"],
            Levels: [],
            QualityRange: new(0, 51, 23),
            SupportedRateControl: [RateControlMode.Cqp],
            Supports10Bit: false,
            SupportsHdr: false,
            MaxConcurrentSessions: 12,
            PixelFormat10Bit: "",
            VendorSpecificFlags: new()
        );

        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            HardwareTarget(nvenc, "RTX 4080", vendorIndex: 0),
            1920,
            1080
        );

        int presetIdx = Array.IndexOf(args, "-preset");
        args[presetIdx + 1].Should().Be("p4");
    }

    [Fact]
    public void BuildCalibrationArguments_EmitsVendorSpecificFlags()
    {
        EncoderInfo amf = new(
            FfmpegName: "h264_amf",
            RequiredVendor: GpuVendor.Amd,
            Presets: ["balanced"],
            Profiles: ["high"],
            Levels: [],
            QualityRange: new(0, 51, 23),
            SupportedRateControl: [RateControlMode.Cqp],
            Supports10Bit: false,
            SupportsHdr: false,
            MaxConcurrentSessions: int.MaxValue,
            PixelFormat10Bit: "",
            VendorSpecificFlags: new() { ["-usage"] = "transcoding" }
        );

        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            HardwareTarget(amf, "Radeon 7900XT", vendorIndex: 0),
            1280,
            720
        );

        int usageIdx = Array.IndexOf(args, "-usage");
        usageIdx.Should().BeGreaterThan(-1);
        args[usageIdx + 1].Should().Be("transcoding");
    }

    [Fact]
    public void BuildCalibrationArguments_IncludesProgressPipe()
    {
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(MakeSoftwareH264()),
            1920,
            1080
        );

        int idx = Array.IndexOf(args, "-progress");
        args[idx + 1].Should().Be("pipe:1");
    }

    [Fact]
    public void BuildCalibrationArguments_CapsFastEncoderFrames_AtSteadyStateLength()
    {
        // libx264 is a fast encoder — gets the long probe (300 frames over
        // ~10s of source) so the steady-state throughput is what gets
        // measured, not first-second spin-up.
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(MakeSoftwareH264()),
            1920,
            1080
        );

        int framesIdx = Array.IndexOf(args, "-frames:v");
        framesIdx.Should().BeGreaterThan(-1);
        int frameCount = int.Parse(args[framesIdx + 1]);
        frameCount.Should().Be(300);
    }

    [Fact]
    public void BuildCalibrationArguments_CapsSlowEncoderFrames_AtShortProbe()
    {
        // libaom-av1 is in the slow-encoder list — gets the short probe
        // (60 frames) so a single tier doesn't block calibration for
        // multiple minutes.
        EncoderInfo libaom = MakeSoftwareH264() with
        {
            FfmpegName = "libaom-av1",
        };
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            new(VideoCodecType.Av1, libaom, Device: null, VendorIndex: 0),
            1920,
            1080
        );

        int framesIdx = Array.IndexOf(args, "-frames:v");
        framesIdx.Should().BeGreaterThan(-1);
        int frameCount = int.Parse(args[framesIdx + 1]);
        frameCount.Should().Be(60);
    }

    // ──────────────────────────────────────────────────────────────────────────
    // SelectCandidates
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void SelectCandidates_ExcludesHwEncodersForMissingVendor()
    {
        Mock<IHardwareCapabilities> hardware = new();
        hardware.Setup(h => h.Gpus).Returns([]); // no GPUs installed

        HardwareBenchmark sut = NewBenchmark(hardware.Object);

        List<EncoderInfo> candidates = [.. sut.SelectCandidates().Select(c => c.Encoder)];

        // Software encoders (no RequiredVendor) must remain.
        candidates.Should().Contain(e => e.FfmpegName == "libx264");
        // Hardware encoders must be filtered out.
        candidates.Should().NotContain(e => e.FfmpegName == "h264_nvenc");
        candidates.Should().NotContain(e => e.FfmpegName == "h264_amf");
        candidates.Should().NotContain(e => e.FfmpegName == "h264_qsv");
    }

    [Fact]
    public void SelectCandidates_IncludesHwEncodersForPresentVendor()
    {
        Mock<IHardwareCapabilities> hardware = new();
        hardware
            .Setup(h => h.Gpus)
            .Returns([
                new(
                    Vendor: GpuVendor.Nvidia,
                    Name: "RTX 4080",
                    VramMb: 16_384,
                    MaxEncoderSessions: 12,
                    SupportedCodecs: [VideoCodecType.H264, VideoCodecType.H265]
                ),
            ]);

        HardwareBenchmark sut = NewBenchmark(hardware.Object);

        List<string> names = [.. sut.SelectCandidates().Select(c => c.Encoder.FfmpegName)];

        names.Should().Contain("h264_nvenc");
        names.Should().NotContain("h264_amf");
    }

    [Fact]
    public void SelectCandidates_MultipleNvidiaGpus_YieldsOncePerDeviceWithDistinctIndex()
    {
        Mock<IHardwareCapabilities> hardware = new();
        hardware
            .Setup(h => h.Gpus)
            .Returns([
                new(
                    Vendor: GpuVendor.Nvidia,
                    Name: "RTX 4080",
                    VramMb: 16_384,
                    MaxEncoderSessions: 12,
                    SupportedCodecs: [VideoCodecType.H264, VideoCodecType.H265]
                ),
                new(
                    Vendor: GpuVendor.Nvidia,
                    Name: "RTX 3060",
                    VramMb: 12_288,
                    MaxEncoderSessions: 8,
                    SupportedCodecs: [VideoCodecType.H264, VideoCodecType.H265]
                ),
            ]);

        HardwareBenchmark sut = NewBenchmark(hardware.Object);

        List<CalibrationTarget> nvencH264 =
        [
            .. sut.SelectCandidates().Where(c => c.Encoder.FfmpegName == "h264_nvenc"),
        ];

        nvencH264.Should().HaveCount(2);
        nvencH264.Select(c => c.VendorIndex).Should().BeEquivalentTo([0, 1]);
        nvencH264.Select(c => c.Device!.Name).Should().BeEquivalentTo("RTX 4080", "RTX 3060");
    }

    [Fact]
    public void SelectCandidates_MixedVendors_IndexesEachVendorSeparately()
    {
        Mock<IHardwareCapabilities> hardware = new();
        hardware
            .Setup(h => h.Gpus)
            .Returns([
                new(
                    Vendor: GpuVendor.Nvidia,
                    Name: "RTX 4080",
                    VramMb: 16_384,
                    MaxEncoderSessions: 12,
                    SupportedCodecs: [VideoCodecType.H264]
                ),
                new(
                    Vendor: GpuVendor.Intel,
                    Name: "Arc A770",
                    VramMb: 16_384,
                    MaxEncoderSessions: 8,
                    SupportedCodecs: [VideoCodecType.H264]
                ),
                new(
                    Vendor: GpuVendor.Nvidia,
                    Name: "RTX 3060",
                    VramMb: 12_288,
                    MaxEncoderSessions: 8,
                    SupportedCodecs: [VideoCodecType.H264]
                ),
            ]);

        HardwareBenchmark sut = NewBenchmark(hardware.Object);

        List<CalibrationTarget> targets = [.. sut.SelectCandidates()];

        CalibrationTarget[] nvenc = [.. targets.Where(t => t.Encoder.FfmpegName == "h264_nvenc")];
        nvenc.Should().HaveCount(2);
        // Vendor-relative indexing: Nvidia positions inside the Nvidia-only list,
        // NOT positions inside the global Gpus list.
        nvenc.Select(t => t.VendorIndex).Should().BeEquivalentTo([0, 1]);

        CalibrationTarget[] qsv = [.. targets.Where(t => t.Encoder.FfmpegName == "h264_qsv")];
        qsv.Should().HaveCount(1);
        qsv[0].VendorIndex.Should().Be(0);
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Hardware init args — must be emitted per vendor so multi-GPU boxes
    // actually exercise each card instead of silently defaulting to GPU 0.
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void BuildCalibrationArguments_Nvidia_EmitsCudaInitWithVendorIndex()
    {
        EncoderInfo nvenc = new(
            FfmpegName: "h264_nvenc",
            RequiredVendor: GpuVendor.Nvidia,
            Presets: ["p1", "p4", "p7"],
            Profiles: ["high"],
            Levels: [],
            QualityRange: new(0, 51, 23),
            SupportedRateControl: [RateControlMode.Cqp],
            Supports10Bit: false,
            SupportsHdr: false,
            MaxConcurrentSessions: 12,
            PixelFormat10Bit: "",
            VendorSpecificFlags: new()
        );

        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            HardwareTarget(nvenc, "RTX 3060", vendorIndex: 1),
            1920,
            1080
        );

        int initIdx = Array.IndexOf(args, "-init_hw_device");
        initIdx.Should().BeGreaterThan(-1);
        args[initIdx + 1].Should().Be("cuda=cu:1");

        int gpuIdx = Array.IndexOf(args, "-gpu");
        gpuIdx.Should().BeGreaterThan(-1);
        args[gpuIdx + 1].Should().Be("1");
    }

    [Fact]
    public void BuildCalibrationArguments_IntelVaapi_InitializesDeviceAndUploadsFrames()
    {
        EncoderInfo vaapi = MakeSoftwareH264() with
        {
            FfmpegName = "h264_vaapi",
            RequiredVendor = GpuVendor.Intel,
        };

        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            HardwareTarget(vaapi, "Intel GPU", vendorIndex: 0),
            1920,
            1080
        );

        int deviceIndex = Array.IndexOf(args, "-vaapi_device");
        deviceIndex.Should().BeGreaterThan(-1);
        args[deviceIndex + 1].Should().Be("/dev/dri/renderD128");
        deviceIndex.Should().BeLessThan(Array.IndexOf(args, "-i"));
        int filterIndex = Array.IndexOf(args, "-vf");
        filterIndex.Should().BeGreaterThan(-1);
        args[filterIndex + 1].Should().Be("format=nv12,hwupload");
    }

    [Fact]
    public void BuildCalibrationArguments_Software_DoesNotEmitHwInit()
    {
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(MakeSoftwareH264()),
            1920,
            1080
        );

        args.Should().NotContain("-init_hw_device");
        args.Should().NotContain("-filter_hw_device");
        args.Should().NotContain("-gpu");
    }

    // ──────────────────────────────────────────────────────────────────────────
    // TiersForTarget — 4K gating based on VRAM
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TiersForTarget_FastSoftwareTarget_IncludesUhd()
    {
        // libx264 is in the fast-software-encoder list — gets a 4K probe
        // so the speed index has a real reading instead of extrapolation.
        CalibrationTarget target = SoftwareTarget(MakeSoftwareH264());
        (int W, int H)[] tiers = [.. HardwareBenchmark.TiersForTarget(target)];

        tiers.Should().Contain((3840, 2160));
        tiers.Should().Contain((1920, 1080));
    }

    [Fact]
    public void TiersForTarget_SlowSoftwareTarget_SkipsUhd()
    {
        // libaom-av1 / librav1e at 4K take 5+ minutes per probe — explicitly
        // excluded from the UHD tier so a single slow encoder doesn't block
        // the whole calibration.
        EncoderInfo libaom = MakeSoftwareH264() with
        {
            FfmpegName = "libaom-av1",
        };
        CalibrationTarget target = new(VideoCodecType.Av1, libaom, Device: null, VendorIndex: 0);
        (int W, int H)[] tiers = [.. HardwareBenchmark.TiersForTarget(target)];

        tiers.Should().NotContain((3840, 2160));
        tiers.Should().Contain((1920, 1080));
    }

    [Fact]
    public void TiersForTarget_HighVramGpu_IncludesUhd()
    {
        // 16 GB GPU — UHD tier must come FIRST so heavy tier is dispatched
        // while the benchmark is still warm, not after 3 smaller ones already ran.
        EncoderInfo nvenc = new(
            FfmpegName: "h264_nvenc",
            RequiredVendor: GpuVendor.Nvidia,
            Presets: ["p4"],
            Profiles: ["high"],
            Levels: [],
            QualityRange: new(0, 51, 23),
            SupportedRateControl: [RateControlMode.Cq],
            Supports10Bit: false,
            SupportsHdr: false,
            MaxConcurrentSessions: 12,
            PixelFormat10Bit: "",
            VendorSpecificFlags: new()
        );
        CalibrationTarget target = HardwareTarget(nvenc, "RTX 4080", vendorIndex: 0);

        (int W, int H)[] tiers = [.. HardwareBenchmark.TiersForTarget(target)];

        tiers[0].Should().Be((3840, 2160));
        tiers.Length.Should().Be(4);
    }

    [Fact]
    public void TiersForTarget_LowVramGpu_SkipsUhd()
    {
        // A card with 2 GB VRAM (below the 4 GB / 4000 MB cut-off) should
        // not attempt 4K — the probe risks OOM or a tiled fallback that
        // misrepresents real throughput. The threshold is 4000 MB rather
        // than 6 GB because Windows wmic reports AdapterRAM as a uint32
        // that overflows at 4095 MB on 8GB+ cards (tested on RTX 2080
        // SUPER, returns 4095 MB instead of 8192 MB). Lowering the
        // threshold keeps real 8GB+ cards on the 4K-capable side; this
        // test pins genuinely low-VRAM iGPUs to the no-4K side.
        EncoderInfo qsv = new(
            FfmpegName: "h264_qsv",
            RequiredVendor: GpuVendor.Intel,
            Presets: ["medium"],
            Profiles: ["high"],
            Levels: [],
            QualityRange: new(1, 51, 23),
            SupportedRateControl: [RateControlMode.Icq],
            Supports10Bit: false,
            SupportsHdr: false,
            MaxConcurrentSessions: int.MaxValue,
            PixelFormat10Bit: "",
            VendorSpecificFlags: new()
        );
        GpuDevice lowVram = new(
            Vendor: GpuVendor.Intel,
            Name: "UHD 630",
            VramMb: 2_048,
            MaxEncoderSessions: int.MaxValue,
            SupportedCodecs: [VideoCodecType.H264]
        );
        CalibrationTarget target = new(VideoCodecType.H264, qsv, lowVram, VendorIndex: 0);

        (int W, int H)[] tiers = [.. HardwareBenchmark.TiersForTarget(target)];

        tiers.Should().NotContain((3840, 2160));
    }

    // ──────────────────────────────────────────────────────────────────────────
    // CalibrateAsync
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CalibrateAsync_PopulatesIndexFromProgressOutput()
    {
        Mock<IProcessRunner> runner = new();
        runner
            .Setup(r =>
                r.RunAsync(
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
                    string[] _,
                    Action<string>? onStdOut,
                    Action<string>? _,
                    string? _,
                    CancellationToken _
                ) =>
                {
                    // Feed a typical ffmpeg -progress payload: 60 fps, end marker.
                    onStdOut?.Invoke("frame=150");
                    onStdOut?.Invoke("fps=60");
                    onStdOut?.Invoke("speed=2.0x");
                    onStdOut?.Invoke("progress=end");
                    return Task.FromResult(
                        new ProcessResult(
                            ExitCode: 0,
                            StdOut: "",
                            StdErr: "",
                            Duration: TimeSpan.Zero
                        )
                    );
                }
            );

        Mock<IHardwareCapabilities> hardware = new();
        hardware.Setup(h => h.Gpus).Returns([]);

        Mock<ISpeedIndexStore> store = new();

        HardwareBenchmark sut = NewBenchmark(hardware.Object, runner.Object, store.Object);

        SpeedIndex index = await sut.CalibrateAsync(CancellationToken.None);

        index.Measurements.Should().NotBeEmpty();
        index.Measurements.Values.Should().AllSatisfy(m => m.Fps.Should().Be(60));
        index.Measurements.Values.Should().AllSatisfy(m => m.SpeedMultiplier.Should().Be(2.0));
        store.Verify(s => s.Save(It.IsAny<SpeedIndex>()), Times.Once);
    }

    [Fact]
    public async Task CalibrateAsync_TwoOverlappingCalls_NeverRunProbesConcurrently()
    {
        int concurrent = 0;
        int maxConcurrent = 0;
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        Mock<IProcessRunner> runner = new();
        runner
            .Setup(r =>
                r.RunAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                async (
                    string _,
                    string[] _,
                    Action<string>? onStdOut,
                    Action<string>? _,
                    string? _,
                    CancellationToken _
                ) =>
                {
                    int now = Interlocked.Increment(ref concurrent);
                    int seen;
                    while (now > (seen = Volatile.Read(ref maxConcurrent)))
                        Interlocked.CompareExchange(ref maxConcurrent, now, seen);

                    await gate.Task;

                    onStdOut?.Invoke("fps=60");
                    onStdOut?.Invoke("speed=2.0x");
                    onStdOut?.Invoke("progress=end");
                    Interlocked.Decrement(ref concurrent);
                    return new ProcessResult(
                        ExitCode: 0,
                        StdOut: "",
                        StdErr: "",
                        Duration: TimeSpan.Zero
                    );
                }
            );

        Mock<IHardwareCapabilities> hardware = new();
        hardware.Setup(h => h.Gpus).Returns([]);
        Mock<ISpeedIndexStore> store = new();

        HardwareBenchmark sut = NewBenchmark(hardware.Object, runner.Object, store.Object);

        Task<SpeedIndex> first = sut.CalibrateAsync(CancellationToken.None);
        Task<SpeedIndex> second = sut.CalibrateAsync(CancellationToken.None);

        // Give both calls time to reach the process runner.
        await Task.Delay(500);

        Volatile.Read(ref maxConcurrent).Should().Be(1, "only one calibration may probe at a time");
        sut.IsRunning.Should().BeTrue();

        gate.SetResult();
        await Task.WhenAll(first, second);

        sut.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task CalibrateAsync_LowAvailableMemory_StartsNoSoftwareUhdProbe()
    {
        List<string> started = [];
        Mock<IProcessRunner> runner = RecordingRunner(started);
        Mock<IResourceMonitor> monitor = new();
        monitor.Setup(m => m.GetAvailableMemoryMb()).Returns(2_048);

        HardwareBenchmark sut = NewBenchmark(
            processRunner: runner.Object,
            resourceMonitor: monitor.Object
        );

        await sut.CalibrateAsync(CancellationToken.None);

        started.Should().NotBeEmpty("the small tiers still fit in 2 GB");
        started.Should().NotContain(a => a.Contains("size=3840x2160"));
    }

    [Fact]
    public async Task CalibrateAsync_PlentyOfMemory_RunsEveryProbe()
    {
        List<string> started = [];
        Mock<IProcessRunner> runner = RecordingRunner(started);
        Mock<IResourceMonitor> monitor = new();
        monitor.Setup(m => m.GetAvailableMemoryMb()).Returns(65_536);

        HardwareBenchmark sut = NewBenchmark(
            processRunner: runner.Object,
            resourceMonitor: monitor.Object
        );

        await sut.CalibrateAsync(CancellationToken.None);

        // 3 fast software encoders x 4 tiers + 3 other software encoders x 3 tiers,
        // and libx265 and libsvtav1 once more in 10-bit.
        started.Should().HaveCount(29);
        started.Count(a => a.Contains("size=3840x2160")).Should().Be(5);
    }

    [Fact]
    public async Task CalibrateAsync_NoMemoryReading_RunsEveryProbe()
    {
        List<string> started = [];
        Mock<IProcessRunner> runner = RecordingRunner(started);

        HardwareBenchmark sut = NewBenchmark(processRunner: runner.Object);

        await sut.CalibrateAsync(CancellationToken.None);

        started.Should().HaveCount(29);
    }

    [Fact]
    public async Task CalibrateAsync_SkippedProbe_KeepsCachedReadingAndSavesIndex()
    {
        SpeedKey uhdKey = new(VideoCodecType.H264, "libx264", 3840, null);
        SpeedIndex cached = new(new() { [uhdKey] = new(12, 0.4, DateTime.UtcNow.AddDays(-3)) });
        Mock<ISpeedIndexStore> store = new();
        store.Setup(s => s.Load()).Returns(cached);
        Mock<IResourceMonitor> monitor = new();
        monitor.Setup(m => m.GetAvailableMemoryMb()).Returns(2_048);

        HardwareBenchmark sut = NewBenchmark(
            processRunner: RecordingRunner([]).Object,
            store: store.Object,
            resourceMonitor: monitor.Object
        );

        SpeedIndex index = await sut.CalibrateAsync(CancellationToken.None);

        index.Measurements[uhdKey].Fps.Should().Be(12);
        store.Verify(s => s.Save(It.IsAny<SpeedIndex>()), Times.Once);
    }

    [Theory]
    [InlineData("libx264", 3840, 2160, 4_827)]
    [InlineData("libx264", 1920, 1080, 1_287)]
    [InlineData("libx265", 3840, 2160, 5_051)]
    [InlineData("libx265", 1920, 1080, 1_645)]
    [InlineData("libsvtav1", 3840, 2160, 9_141)]
    [InlineData("libsvtav1", 1920, 1080, 2_548)]
    [InlineData("libsvtav1", 854, 480, 831)]
    [InlineData("libaom-av1", 1920, 1080, 993)]
    [InlineData("librav1e", 1920, 1080, 1_286)]
    [InlineData("libvpx-vp9", 1920, 1080, 582)]
    public void EstimatePeakMb_CoversTheMeasuredPeak(string encoder, int w, int h, long measuredMb)
    {
        CalibrationMemoryGuard
            .EstimatePeakMb(encoder, w, h)
            .Should()
            .BeGreaterThanOrEqualTo(measuredMb);
    }

    [Fact]
    public void SkipReason_UnknownAvailableMemory_RunsTheProbe()
    {
        CalibrationMemoryGuard.SkipReason("libsvtav1", 3840, 2160, 0).Should().BeNull();
    }

    [Fact]
    public void SkipReason_BelowUhdFloor_SkipsEvenTheCheapestEncoder()
    {
        CalibrationMemoryGuard.SkipReason("libx264", 3840, 2160, 4_096).Should().NotBeNull();
    }

    [Fact]
    public void BuildCalibrationArguments_SoftwareProbe_CapsThreadsToTheEncodeQueueBudget()
    {
        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            SoftwareTarget(MakeSoftwareH264()),
            3840,
            2160
        );

        int threadsIdx = Array.IndexOf(args, "-threads");
        threadsIdx.Should().BeGreaterThan(-1);
        args[threadsIdx + 1].Should().Be(EncodeThreadBudget.SoftwareEncode.ToString());
    }

    [Fact]
    public void BuildCalibrationArguments_HardwareProbe_LeavesThreadsAlone()
    {
        EncoderInfo nvenc = MakeSoftwareH264() with
        {
            FfmpegName = "h264_nvenc",
            RequiredVendor = GpuVendor.Nvidia,
            Presets = ["p4"],
        };

        string[] args = CalibrationArgumentBuilder.BuildCalibrationArguments(
            HardwareTarget(nvenc, "RTX 4080", vendorIndex: 0),
            1920,
            1080
        );

        args.Should().NotContain("-threads");
    }

    [Fact]
    public async Task CalibrateAsync_SkipsFailedEncoderRuns()
    {
        Mock<IProcessRunner> runner = new();
        runner
            .Setup(r =>
                r.RunAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                Task.FromResult(
                    new ProcessResult(
                        ExitCode: 1,
                        StdOut: "",
                        StdErr: "boom",
                        Duration: TimeSpan.Zero
                    )
                )
            );

        Mock<IHardwareCapabilities> hardware = new();
        hardware.Setup(h => h.Gpus).Returns([]);
        Mock<ISpeedIndexStore> store = new();

        HardwareBenchmark sut = NewBenchmark(hardware.Object, runner.Object, store.Object);

        SpeedIndex index = await sut.CalibrateAsync(CancellationToken.None);

        index.Measurements.Should().BeEmpty();
    }

    [Fact]
    public void NeedsRecalibration_EmptyCache_ReturnsTrue()
    {
        Mock<ISpeedIndexStore> store = new();
        store.Setup(s => s.Load()).Returns((SpeedIndex?)null);
        store.Setup(s => s.LastCalibratedAt).Returns((DateTime?)null);

        HardwareBenchmark sut = NewBenchmark(store: store.Object);

        sut.NeedsRecalibration().Should().BeTrue();
    }

    [Fact]
    public void NeedsRecalibration_OldCache_ReturnsTrue()
    {
        Mock<ISpeedIndexStore> store = new();
        SpeedIndex index = new(
            new()
            {
                [new(VideoCodecType.H264, "libx264", 1920, null)] = new(
                    60,
                    2.0,
                    DateTime.UtcNow.AddDays(-60)
                ),
            }
        );
        store.Setup(s => s.Load()).Returns(index);
        store.Setup(s => s.LastCalibratedAt).Returns(DateTime.UtcNow.AddDays(-60));

        HardwareBenchmark sut = NewBenchmark(store: store.Object);

        sut.NeedsRecalibration().Should().BeTrue();
    }

    [Fact]
    public void NeedsRecalibration_FreshCache_ReturnsFalse()
    {
        Mock<ISpeedIndexStore> store = new();
        SpeedIndex index = new(
            new()
            {
                [new(VideoCodecType.H264, "libx264", 1920, null)] = new(
                    60,
                    2.0,
                    DateTime.UtcNow.AddDays(-1)
                ),
            }
        );
        store.Setup(s => s.Load()).Returns(index);
        store.Setup(s => s.LastCalibratedAt).Returns(DateTime.UtcNow.AddDays(-1));
        // Fresh cache means the schema version also matches the current
        // build's BenchmarkSchemaVersion — without this the version-mismatch
        // branch fires and forces recalibration regardless of calendar age.
        store
            .Setup(s => s.LoadedSchemaVersion)
            .Returns(HardwareBenchmark.BenchmarkSchemaVersion);

        HardwareBenchmark sut = NewBenchmark(store: store.Object);

        sut.NeedsRecalibration().Should().BeFalse();
    }

    [Fact]
    public void NeedsRecalibration_OlderSchemaVersion_ReturnsTrue()
    {
        // A cache file written by an older benchmark version measured a
        // different probe shape — the numbers are not comparable to what
        // current code would emit and must be discarded even when the
        // calendar grace window has not elapsed.
        Mock<ISpeedIndexStore> store = new();
        SpeedIndex index = new(
            new()
            {
                [new(VideoCodecType.H264, "libx264", 1920, null)] = new(
                    60,
                    2.0,
                    DateTime.UtcNow.AddHours(-1)
                ),
            }
        );
        store.Setup(s => s.Load()).Returns(index);
        store.Setup(s => s.LastCalibratedAt).Returns(DateTime.UtcNow.AddHours(-1));
        store.Setup(s => s.LoadedSchemaVersion).Returns(0);

        HardwareBenchmark sut = NewBenchmark(store: store.Object);

        sut.NeedsRecalibration().Should().BeTrue();
    }

    [Fact]
    public void NeedsRecalibration_NullSchemaVersion_ReturnsTrue()
    {
        // Cache files written before the SchemaVersion field existed load
        // with LoadedSchemaVersion = null. Treat null as "older than every
        // shipped version" so we recalibrate instead of trusting unknown
        // numbers.
        Mock<ISpeedIndexStore> store = new();
        SpeedIndex index = new(
            new()
            {
                [new(VideoCodecType.H264, "libx264", 1920, null)] = new(
                    60,
                    2.0,
                    DateTime.UtcNow.AddHours(-1)
                ),
            }
        );
        store.Setup(s => s.Load()).Returns(index);
        store.Setup(s => s.LastCalibratedAt).Returns(DateTime.UtcNow.AddHours(-1));
        store.Setup(s => s.LoadedSchemaVersion).Returns((int?)null);

        HardwareBenchmark sut = NewBenchmark(store: store.Object);

        sut.NeedsRecalibration().Should().BeTrue();
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Helpers
    // ──────────────────────────────────────────────────────────────────────────

    private static HardwareBenchmark NewBenchmark(
        IHardwareCapabilities? hardware = null,
        IProcessRunner? processRunner = null,
        ISpeedIndexStore? store = null,
        IResourceMonitor? resourceMonitor = null
    )
    {
        Mock<IHardwareCapabilities> hw = new();
        hw.Setup(h => h.Gpus).Returns([]);
        IHardwareCapabilities hwImpl = hardware ?? hw.Object;

        IProcessRunner runner =
            processRunner ?? new Mock<IProcessRunner>(MockBehavior.Loose).Object;
        ISpeedIndexStore storeImpl = store ?? new Mock<ISpeedIndexStore>().Object;

        return new(
            new(),
            hwImpl,
            runner,
            storeImpl,
            new() { FfmpegPathOverride = "ffmpeg", FfprobePathOverride = "ffprobe" },
            NullLogger<HardwareBenchmark>.Instance,
            resourceMonitor: resourceMonitor
        );
    }

    [Fact]
    public async Task CalibrateAsync_PausedDuringAProbe_MeasuresThatProbeAgain()
    {
        // A probe frozen halfway reports a speed the machine does not have.
        List<string> undisturbed = [];
        await NewBenchmark(processRunner: RecordingRunner(undisturbed).Object)
            .CalibrateAsync(CancellationToken.None);

        BackgroundPause pause = new();
        List<string> started = [];
        Mock<IProcessRunner> inner = RecordingRunner(started);
        Mock<IProcessRunner> runner = new();
        runner
            .Setup(r =>
                r.RunAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                async (
                    string path,
                    string[] args,
                    Action<string>? onStdOut,
                    Action<string>? onStdErr,
                    string? folder,
                    CancellationToken ct
                ) =>
                {
                    if (started.Count == 0)
                    {
                        pause.Pause();
                        await Task.Delay(20, ct);
                        pause.Resume();
                    }

                    return await inner.Object.RunAsync(path, args, onStdOut, onStdErr, folder, ct);
                }
            );

        async Task CalibrateInBackground()
        {
            BackgroundWork.MarkFlow(pause, CancellationToken.None);
            await NewBenchmark(processRunner: runner.Object).CalibrateAsync(CancellationToken.None);
        }
        await CalibrateInBackground();

        started.Should().HaveCount(undisturbed.Count + 1);
        started[1].Should().Be(started[0]);
    }

    private static Mock<IProcessRunner> RecordingRunner(List<string> started)
    {
        Mock<IProcessRunner> runner = new();
        runner
            .Setup(r =>
                r.RunAsync(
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
                    string[] args,
                    Action<string>? onStdOut,
                    Action<string>? _,
                    string? _,
                    CancellationToken _
                ) =>
                {
                    started.Add(string.Join(' ', args));
                    onStdOut?.Invoke("fps=60");
                    onStdOut?.Invoke("progress=end");
                    return Task.FromResult(new ProcessResult(0, "", "", TimeSpan.Zero));
                }
            );
        return runner;
    }

    private static EncoderInfo MakeSoftwareH264() =>
        new(
            FfmpegName: "libx264",
            RequiredVendor: null,
            Presets: ["ultrafast", "fast", "medium", "slow", "veryslow"],
            Profiles: ["high"],
            Levels: ["4.1"],
            QualityRange: new(0, 51, 23),
            SupportedRateControl: [RateControlMode.Crf],
            Supports10Bit: true,
            SupportsHdr: false,
            MaxConcurrentSessions: int.MaxValue,
            PixelFormat10Bit: "yuv420p10le",
            VendorSpecificFlags: new()
        );

    private static CalibrationTarget SoftwareTarget(EncoderInfo encoder) =>
        new(VideoCodecType.H264, encoder, Device: null, VendorIndex: 0);

    private static CalibrationTarget HardwareTarget(
        EncoderInfo encoder,
        string deviceName,
        int vendorIndex
    )
    {
        GpuDevice device = new(
            Vendor: encoder.RequiredVendor ?? GpuVendor.Nvidia,
            Name: deviceName,
            VramMb: 16_384,
            MaxEncoderSessions: 12,
            SupportedCodecs: [VideoCodecType.H264, VideoCodecType.H265]
        );
        return new(VideoCodecType.H264, encoder, device, vendorIndex);
    }
}
