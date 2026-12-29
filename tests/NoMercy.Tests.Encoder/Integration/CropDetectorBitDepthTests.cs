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
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.ContentAnalysis;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Tests.Encoder.Storage;

namespace NoMercy.Tests.Encoder.Integration;

[Trait("Category", "Integration")]
public sealed class CropDetectorBitDepthTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "nomercy-crop-test-" + Guid.NewGuid().ToString("N")[..8]
    );

    public CropDetectorBitDepthTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // Black is 16 in 8-bit video and 64 in 10-bit. A limit of 24 took the bars of a
    // 10-bit file for picture, so they stayed in the encode.
    [SkippableTheory]
    [InlineData("yuv420p", false)]
    [InlineData("yuv420p10le", false)]
    [InlineData("yuv420p10le", true)]
    public async Task ALetterboxIsCutAtEveryBitDepth(string pixelFormat, bool isHdr)
    {
        string? ffmpegPath = NoMercyFfmpegProbe.ResolveFfmpegPath();
        Skip.If(ffmpegPath is null, "ffmpeg is not installed.");

        CropResult result = await DetectAsync(
            ffmpegPath,
            $"{Letterboxed(seconds: 200)},format={pixelFormat}",
            isHdr
        );

        Assert.Equal("320x180 at 0,30", $"{result.Width}x{result.Height} at {result.X},{result.Y}");
        Assert.True(result.ShouldCrop);
    }

    // An episode can open with bars and fill the frame later. Its first four minutes
    // decided for the whole file, so the later picture lost its top and bottom.
    [SkippableTheory]
    [InlineData(260, 100)]
    [InlineData(100, 260)]
    public async Task PictureThatFillsTheFrameInOnePartIsNeverCut(int barSeconds, int fullSeconds)
    {
        string? ffmpegPath = NoMercyFfmpegProbe.ResolveFfmpegPath();
        Skip.If(ffmpegPath is null, "ffmpeg is not installed.");

        string full = $"testsrc2=size=320x240:rate=5:duration={fullSeconds}";
        CropResult result = await DetectAsync(
            ffmpegPath,
            $"{Letterboxed(barSeconds)}[bars];{full}[full];[bars][full]concat=n=2:v=1,format=yuv420p",
            isHdr: false
        );

        Assert.False(result.ShouldCrop);
    }

    private static string Letterboxed(int seconds) =>
        $"testsrc2=size=320x180:rate=5:duration={seconds},pad=320:240:0:30:black";

    private async Task<CropResult> DetectAsync(string ffmpegPath, string picture, bool isHdr)
    {
        ProcessRunner processRunner = new(NullLogger<ProcessRunner>.Instance);
        string source = Path.Combine(_folder, "source.mkv");
        string[] args = ["-hide_banner", "-f", "lavfi", "-i", picture, "-c:v", "ffv1", source];

        ProcessResult made = await processRunner.RunAsync(
            ffmpegPath,
            args,
            workingDirectory: null,
            CancellationToken.None
        );
        Assert.Equal(0, made.ExitCode);

        CropDetector detector = new(
            new()
            {
                FfmpegPathOverride = ffmpegPath,
                FfprobePathOverride = NoMercyFfmpegProbe.ResolveFfprobePath(ffmpegPath),
            },
            processRunner,
            TestStorageFactory.CreateLocal(),
            NullLogger<CropDetector>.Instance
        );

        return await detector.DetectAsync(
            source,
            sourceVideoFileId: null,
            sourceIsHdr: isHdr,
            CancellationToken.None
        );
    }
}
