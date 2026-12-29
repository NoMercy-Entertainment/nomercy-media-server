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

using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Encoder.Progress;
using NoMercy.Resources;
using NoMercy.Storage;

namespace NoMercy.Encoder.ContentAnalysis;

/// <summary>
/// Finds black bars by running FFmpeg's <c>cropdetect</c> filter on short samples
/// spread over the whole input. Only what is black in every sample counts as a bar,
/// so picture that fills the frame in one part of the file is never cut.
/// </summary>
public partial class CropDetector(
    EncoderOptions options,
    IProcessRunner processRunner,
    IStorage storage,
    ILogger<CropDetector> logger,
    IAnalysisProgressObserver? progress = null,
    CropResultCache? resultCache = null
) : ICropDetector
{
    private readonly CropResultCache _resultCache = resultCache ?? new();

    // Minimum number of observations before a sample is trusted. Protects
    // against one-off black frames producing spurious crops.
    private const int MinObservations = 5;

    // Leaves out studio logos and credits, which can fill a frame the film does not.
    private const double FirstShare = 0.10;
    private const double LastShare = 0.85;
    private const int ShortSourceSeconds = 600;

    private const int SampleSpacingSeconds = 30;
    private const int MaxSamples = 120;
    private const int FramesPerSample = 12;
    private const int MaxParallelSamples = 4;

    private sealed record SourceFacts(bool IsHdr, double? DurationSeconds);

    private sealed record ScanOutcome(CropArea? Picture, Dictionary<string, int> Observations);

    // round=4 forces detected crop dimensions to multiples of 4. Multiples
    // of 2 (the previous default) tripped a handful of HEVC encoders that
    // require modulo-4 — and the visual difference between mod2 and mod4
    // crops is imperceptible.
    //
    // The black-bar threshold (cropdetect limit) is transfer-dependent. SDR
    // black sits at code value 16 (or 0 for full-range), so limit=24 catches
    // it. HDR/PQ (smpte2084) and HLG (arib-std-b67) map "black" to a much
    // higher code value plus mastering noise, so limit=24 sees the whole
    // frame as picture and reports NO crop — baking the letterbox into a
    // stream-copy. HDR sources therefore need a higher limit. Measured on a
    // real 2160p HDR10 source: limit=24 → crop=3840:2160:0:0 (wrong),
    // limit=128 → crop=3616:1608:224:276 (the actual scope frame).
    //
    // A share of the range, never a plain code value: ffmpeg scales a share to the
    // bit depth, and black is 16 in 8-bit video but 64 in 10-bit.
    private const string SdrCropDetectLimit = "24/255";
    private const string HdrCropDetectLimit = "128/1023";

    private static string CropDetectFilter(bool sourceIsHdr) =>
        $"cropdetect=limit={(sourceIsHdr switch { true => HdrCropDetectLimit, false => SdrCropDetectLimit })}:round=4:reset=0";

    private static readonly HashSet<string> HdrTransfers = ["smpte2084", "arib-std-b67"];

    public Task<CropResult> DetectAsync(string inputPath, CancellationToken ct) =>
        DetectAsync(inputPath, sourceVideoFileId: null, sourceIsHdr: false, ct);

    public Task<CropResult> DetectAsync(
        string inputPath,
        Guid? sourceVideoFileId,
        CancellationToken ct
    ) => DetectAsync(inputPath, sourceVideoFileId, sourceIsHdr: false, ct);

    public async Task<CropResult> DetectAsync(
        string inputPath,
        Guid? sourceVideoFileId,
        bool? sourceIsHdr,
        CancellationToken ct
    )
    {
        CropCacheKey? key = TryCacheKey(inputPath, sourceIsHdr);
        if (key is { } known && _resultCache.TryGet(known, out CropResult? cached))
        {
            logger.LogDebug("cropdetect reused for {Input}", inputPath);
            return cached! with { SourceVideoFileId = sourceVideoFileId };
        }

        CropResult fresh = await ScanAsync(inputPath, sourceVideoFileId, sourceIsHdr, ct)
            .ConfigureAwait(false);

        if (key is { } storeKey && fresh.Width > 0)
            _resultCache.Set(storeKey, fresh);

        return fresh;
    }

    private CropCacheKey? TryCacheKey(string inputPath, bool? sourceIsHdr)
    {
        try
        {
            long size = storage.SizeOrZero(inputPath);
            return (size > 0) switch
            {
                true => new(inputPath, size, storage.LastModified(inputPath).UtcTicks, sourceIsHdr),
                false => null,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<CropResult> ScanAsync(
        string inputPath,
        Guid? sourceVideoFileId,
        bool? sourceIsHdr,
        CancellationToken ct
    )
    {
        await using LocalPathLease inputLease = storage.AcquireLocalPath(inputPath);

        SourceFacts facts = await ProbeSourceAsync(inputLease.Path, ct).ConfigureAwait(false);
        if (facts.DurationSeconds is not { } duration)
        {
            logger.LogWarning("No duration for {Input}, so no black bars are cut.", inputPath);
            return Uncropped(sourceVideoFileId, observations: []);
        }

        string jobId = sourceVideoFileId?.ToString("N") ?? Guid.NewGuid().ToString("N");
        IAnalysisProgressObserver observer = progress ?? NullAnalysisProgressObserver.Instance;
        observer.Report(jobId, "crop", 0, "scanning");

        ScanOutcome outcome = await ScanSamplesAsync(
                inputLease.Path,
                SampleStarts(duration),
                sourceIsHdr ?? facts.IsHdr,
                ct
            )
            .ConfigureAwait(false);

        observer.Report(jobId, "crop", 100, "done");

        return outcome.Picture switch
        {
            { } picture => Cropped(sourceVideoFileId, picture, outcome.Observations),
            null => Uncropped(sourceVideoFileId, outcome.Observations),
        };
    }

    private static double[] SampleStarts(double durationSeconds)
    {
        (double first, double last) = (durationSeconds < ShortSourceSeconds) switch
        {
            true => (0, durationSeconds),
            false => (durationSeconds * FirstShare, durationSeconds * LastShare),
        };
        double covered = last - first;
        int count = Math.Clamp((int)(covered / SampleSpacingSeconds), 1, MaxSamples);

        return [.. Enumerable.Range(0, count).Select(index => first + covered * index / count)];
    }

    private async Task<ScanOutcome> ScanSamplesAsync(
        string localPath,
        double[] starts,
        bool isHdr,
        CancellationToken ct
    )
    {
        CropArea? picture = null;
        Dictionary<string, int> observations = [];

        foreach (double[] batch in starts.Chunk(MaxParallelSamples))
        {
            Dictionary<string, int>?[] samples = await Task.WhenAll(
                    batch.Select(start => ScanSampleAsync(localPath, start, isHdr, ct))
                )
                .ConfigureAwait(false);

            foreach (Dictionary<string, int>? sample in samples)
            {
                // A part that cannot be read may hold picture where the rest has bars.
                if (sample is null)
                    return new(Picture: null, observations);

                foreach ((string crop, int count) in sample)
                    observations[crop] = observations.GetValueOrDefault(crop) + count;

                if (PictureOf(sample) is { } seen)
                    picture = picture?.Include(seen) ?? seen;
            }

            if (picture is { X: 0, Y: 0 })
                break;
        }

        return new(picture, observations);
    }

    /// <summary>What cropdetect reports for one short sample; null when ffmpeg fails.</summary>
    private async Task<Dictionary<string, int>?> ScanSampleAsync(
        string localPath,
        double startSeconds,
        bool isHdr,
        CancellationToken ct
    )
    {
        Dictionary<string, int> observations = [];
        ProcessResult result = await processRunner
            .RunAsync(
                options.FfmpegPath,
                SampleArgs(localPath, startSeconds, isHdr),
                onStdOut: null,
                onStdErr: line =>
                {
                    Match match = CropRegex().Match(line);
                    if (!match.Success)
                        return;

                    string crop = match.Groups["crop"].Value;
                    observations[crop] = observations.GetValueOrDefault(crop) + 1;
                },
                workingDirectory: null,
                cancellationToken: ct
            )
            .ConfigureAwait(false);

        if (result.IsSuccess)
            return observations;

        logger.LogWarning(
            "cropdetect returned exit code {ExitCode} at {Start} s, so no black bars are cut.",
            result.ExitCode,
            startSeconds
        );
        return null;
    }

    private static string[] SampleArgs(string localPath, double startSeconds, bool isHdr) =>
        [
            "-hide_banner",
            // Ahead of -i, or it lands on the output and the decoder runs on every core.
            "-threads",
            EncodeThreadBudget.AuxiliaryPass.ToString(),
            // Starts at the key frame before the point, so nothing is decoded only to reach it.
            "-noaccurate_seek",
            "-ss",
            startSeconds.ToString("F3", CultureInfo.InvariantCulture),
            "-i",
            localPath,
            "-frames:v",
            FramesPerSample.ToString(),
            "-an",
            "-sn",
            "-dn",
            "-vf",
            CropDetectFilter(isHdr),
            "-filter_threads",
            EncodeThreadBudget.AuxiliaryPass.ToString(),
            "-f",
            "null",
            "-",
        ];

    private static CropArea? PictureOf(Dictionary<string, int> sample)
    {
        if (sample.Count == 0)
            return null;

        (string crop, int count) = sample.MaxBy(observation => observation.Value);
        if (count < MinObservations)
            return null;

        return CropArea.Parse(crop);
    }

    private static CropResult Uncropped(
        Guid? sourceVideoFileId,
        Dictionary<string, int> observations
    )
    {
        int count = observations.Values.DefaultIfEmpty(0).Max();
        return new(
            0,
            0,
            0,
            0,
            ShouldCrop: false,
            SourceVideoFileId: sourceVideoFileId,
            SampleFramesAnalyzed: count,
            Confidence: ShareOf(count, observations)
        );
    }

    private CropResult Cropped(
        Guid? sourceVideoFileId,
        CropArea picture,
        Dictionary<string, int> observations
    )
    {
        int count = observations.GetValueOrDefault(picture.ToCropValue());
        double confidence = ShareOf(count, observations);
        logger.LogInformation(
            "cropdetect → {Width}x{Height} at ({X},{Y}) ({Count} obs, confidence {Confidence:P0})",
            picture.W,
            picture.H,
            picture.X,
            picture.Y,
            count,
            confidence
        );

        return new(
            picture.W,
            picture.H,
            picture.X,
            picture.Y,
            ShouldCrop: picture is not { X: 0, Y: 0 },
            SourceVideoFileId: sourceVideoFileId,
            SampleFramesAnalyzed: count,
            Confidence: confidence
        );
    }

    private static double ShareOf(int count, Dictionary<string, int> observations) =>
        count switch
        {
            0 => 0,
            _ => (double)count / observations.Values.Sum(),
        };

    private static string[] ProbeArgs(string localPath) =>
        [
            "-v",
            "error",
            "-select_streams",
            "v:0",
            "-show_entries",
            "stream=color_transfer:format=duration",
            "-of",
            "default=noprint_wrappers=1",
            localPath,
        ];

    // The probe answers one "key=value" per line.
    private static SourceFacts FactsOf(string answer)
    {
        Dictionary<string, string> values = answer
            .Split('\n', StringSplitOptions.TrimEntries)
            .Select(line => line.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .GroupBy(pair => pair[0])
            .ToDictionary(group => group.Key, group => group.First()[1]);
        bool isHdr = HdrTransfers.Contains(
            values.GetValueOrDefault("color_transfer", string.Empty)
        );
        bool hasDuration = double.TryParse(
            values.GetValueOrDefault("duration"),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out double duration
        );

        if (!hasDuration || duration is not > 0)
            return new(isHdr, DurationSeconds: null);

        return new(isHdr, duration);
    }

    /// <summary>
    /// Reads the length and the color transfer of the source. Best-effort: a failure
    /// gives no length, and then nothing is cut.
    /// </summary>
    private async Task<SourceFacts> ProbeSourceAsync(string localPath, CancellationToken ct)
    {
        try
        {
            ProcessResult probe = await processRunner
                .RunAsync(
                    options.FfprobePath,
                    ProbeArgs(localPath),
                    workingDirectory: null,
                    cancellationToken: ct
                )
                .ConfigureAwait(false);

            if (!probe.IsSuccess)
                return new(IsHdr: false, DurationSeconds: null);

            return FactsOf(probe.StdOut);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "The source probe failed for {Input}", localPath);
            return new(IsHdr: false, DurationSeconds: null);
        }
    }

    [GeneratedRegex(
        @"crop=(?<crop>\d+:\d+:\d+:\d+)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex CropRegex();
}
