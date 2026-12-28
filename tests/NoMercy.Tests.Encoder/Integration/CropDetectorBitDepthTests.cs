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

        ProcessRunner processRunner = new(NullLogger<ProcessRunner>.Instance);
        string source = await MakeLetterboxedClipAsync(processRunner, ffmpegPath, pixelFormat);
        CropDetector detector = new(
            new() { FfmpegPathOverride = ffmpegPath },
            processRunner,
            TestStorageFactory.CreateLocal(),
            NullLogger<CropDetector>.Instance
        );

        CropResult result = await detector.DetectAsync(
            source,
            sourceVideoFileId: null,
            sourceIsHdr: isHdr,
            CancellationToken.None
        );

        Assert.Equal("320x180 at 0,30", $"{result.Width}x{result.Height} at {result.X},{result.Y}");
        Assert.True(result.ShouldCrop);
    }

    // The scan starts one minute in, so the clip has to be longer than that.
    private async Task<string> MakeLetterboxedClipAsync(
        ProcessRunner processRunner,
        string ffmpegPath,
        string pixelFormat
    )
    {
        string target = Path.Combine(_folder, "letterboxed.mkv");
        string[] args =
        [
            "-hide_banner",
            "-f",
            "lavfi",
            "-i",
            $"testsrc2=size=320x180:rate=5:duration=65,pad=320:240:0:30:black,format={pixelFormat}",
            "-c:v",
            "ffv1",
            target,
        ];

        ProcessResult made = await processRunner.RunAsync(
            ffmpegPath,
            args,
            workingDirectory: null,
            CancellationToken.None
        );
        Assert.Equal(0, made.ExitCode);

        return target;
    }
}
