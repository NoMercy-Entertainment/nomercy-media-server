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
using Newtonsoft.Json.Linq;

namespace NoMercy.Encoder.Analysis;

public record DolbyVisionInfo(
    int Profile,
    int Level,
    bool HasRpu,
    bool HasEl,
    DvBlCompatibility BlCompat
);

public enum DvBlCompatibility
{
    None,
    Hdr10,
    Sdr,
}

/// <summary>The part of a frame that holds picture.</summary>
public record CropArea(int W, int H, int X, int Y)
{
    /// <summary>Reads the <c>W:H:X:Y</c> of a cropdetect line; null for an empty picture.</summary>
    public static CropArea? Parse(string crop)
    {
        int[] sides =
        [
            .. crop.Split(':').Select(side => int.Parse(side, CultureInfo.InvariantCulture)),
        ];

        return sides switch
        {
            [> 0 and int width, > 0 and int height, int x, int y] => new(width, height, x, y),
            _ => null,
        };
    }

    public string ToCropValue() => string.Create(CultureInfo.InvariantCulture, $"{W}:{H}:{X}:{Y}");

    /// <summary>The smallest area that holds the picture of both.</summary>
    public CropArea Include(CropArea other)
    {
        int left = Math.Min(X, other.X);
        int top = Math.Min(Y, other.Y);
        int right = Math.Max(X + W, other.X + other.W);
        int bottom = Math.Max(Y + H, other.Y + other.H);

        return new(right - left, bottom - top, left, top);
    }
}

public record AttachmentInfo(int Index, string Codec, string? Filename, string? MimeType);

public record MediaInfo(
    string FilePath,
    string Format,
    TimeSpan Duration,
    long OverallBitRateKbps,
    long FileSizeBytes,
    IReadOnlyList<VideoStreamInfo> VideoStreams,
    IReadOnlyList<AudioStreamInfo> AudioStreams,
    IReadOnlyList<SubtitleStreamInfo> SubtitleStreams,
    IReadOnlyList<ChapterInfo> Chapters,
    IReadOnlyList<AttachmentInfo> Attachments = null!,
    DolbyVisionInfo? DolbyVision = null,
    bool HasHdr10Plus = false,
    CropArea? DetectedCrop = null,
    double CropAspectRatio = 0,
    string? StereoMode = null,
    string? SphericalProjection = null,
    // Raw ffprobe JSON, retained verbatim for the reconstruction blueprint
    // (see .claude/specs/reconstruction-blueprint/SPEC.md). Null when the
    // caller constructs MediaInfo without going through the analyzer (unit
    // tests using minimal stubs).
    JObject? Ffprobe = null,
    // Length of the video stream itself. Duration is the container's, which ends
    // with its longest stream (audio or subtitles can run past the video, #647).
    TimeSpan? VideoDuration = null
)
{
    public TimeSpan EncodedVideoDuration => VideoDuration ?? Duration;
    public IReadOnlyList<AttachmentInfo> Attachments { get; init; } = Attachments ?? [];
    public bool HasVideo => VideoStreams.Count > 0;
    public bool HasAudio => AudioStreams.Count > 0;
    public bool HasSubtitles => SubtitleStreams.Count > 0;
    public bool HasAttachments => Attachments.Count > 0;

    public bool IsHdr => VideoStreams.Any(v => v.IsHdr);
    public int PrimaryBitDepth => VideoStreams.FirstOrDefault()?.BitDepth ?? 8;
    public bool IsVariableFrameRate => VideoStreams.Any(v => v.IsVariableFrameRate);
    public double PrimaryFrameRate => VideoStreams.FirstOrDefault()?.AverageFrameRate ?? 0;
    public int PrimaryRotation => VideoStreams.FirstOrDefault()?.Rotation ?? 0;
}
