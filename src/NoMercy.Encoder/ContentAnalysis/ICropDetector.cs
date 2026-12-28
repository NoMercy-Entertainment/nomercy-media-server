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

namespace NoMercy.Encoder.ContentAnalysis;

public interface ICropDetector
{
    Task<CropResult> DetectAsync(string inputPath, CancellationToken ct);

    Task<CropResult> DetectAsync(string inputPath, Guid? sourceVideoFileId, CancellationToken ct);

    /// <summary>
    /// Runs crop detection with a transfer-correct black-bar threshold.
    /// <paramref name="sourceIsHdr"/> selects the cropdetect limit (HDR/PQ
    /// black sits far above the SDR threshold); pass the known value from an
    /// already-analysed source, or <c>null</c> to let the detector probe the
    /// colour transfer itself.
    /// </summary>
    Task<CropResult> DetectAsync(
        string inputPath,
        Guid? sourceVideoFileId,
        bool? sourceIsHdr,
        CancellationToken ct
    );
}

/// <summary>
/// Result of a cropdetect pass.
/// <para>
/// <see cref="SourceVideoFileId"/> is supplied by callers that have a video
/// file id handy (e.g. the <c>POST /content-analysis/crop/{video_file_id}</c>
/// endpoint) so the response shape matches the spec without forcing the
/// detector itself to know about persistence.
/// </para>
/// <para>
/// The rectangle holds the picture of every sample. <see cref="SampleFramesAnalyzed"/>
/// is the number of cropdetect observations that saw exactly that rectangle.
/// </para>
/// <para>
/// <see cref="Confidence"/> is the fraction of all observations that saw it (0..1).
/// It is low, or 0, when the bars differ over the file; the rectangle is still safe
/// to cut then, because nothing outside it ever held picture.
/// </para>
/// </summary>
public record CropResult(
    int Width,
    int Height,
    int X,
    int Y,
    bool ShouldCrop,
    Guid? SourceVideoFileId = null,
    int SampleFramesAnalyzed = 0,
    double Confidence = 0
);
