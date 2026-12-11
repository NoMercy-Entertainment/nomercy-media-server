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

namespace NoMercy.MediaProcessing.Jobs.MediaJobs.Support;

/// <summary>
/// The dashboard status line for what the encoder is doing right now. Stream
/// entries are the plan's "{index}:{detail}" strings: "0:1920x1080_copy",
/// "0:eng_ac3", "0:eng_WebVtt".
/// </summary>
public static class EncoderStepMessage
{
    public static string ForStage(
        string stageName,
        IReadOnlyList<string> videoStreams,
        IReadOnlyList<string> audioStreams,
        IReadOnlyList<string> subtitleStreams
    )
    {
        switch (stageName)
        {
            case "Analyze":
                return "Analyzing source";
            case "Validate":
                return "Checking streams";
            case "Plan":
                return "Planning encode";
            case "Build":
                return "Building ffmpeg command";
            case "Finalize":
                return "Finalizing playlists";
            case "Thumbnails":
                return "Generating thumbnail sprites";
            case "Encode":
                return ForEncode(videoStreams, audioStreams, subtitleStreams);
            case "Building Master Playlist":
                return "Building master playlist";
            case "Extracting chapters":
                return "Extracting chapters";
            case "Extracting fonts":
                return "Extracting fonts";
        }

        if (stageName.StartsWith("Pass 1", StringComparison.Ordinal))
            return $"{ForEncode(videoStreams, audioStreams, subtitleStreams)} (first pass)";
        if (stageName.StartsWith("Pass 2", StringComparison.Ordinal))
            return $"{ForEncode(videoStreams, audioStreams, subtitleStreams)} (second pass)";
        if (stageName.StartsWith("Whisper transcription", StringComparison.Ordinal))
            return $"Transcribing speech{stageName["Whisper transcription".Length..]}";

        return stageName;
    }

    public static string ForEncode(
        IReadOnlyList<string> videoStreams,
        IReadOnlyList<string> audioStreams,
        IReadOnlyList<string> subtitleStreams
    )
    {
        List<string> parts = [];

        if (videoStreams.Count > 0)
            parts.Add(string.Join(", ", videoStreams.Select(DescribeVideo)));
        if (audioStreams.Count > 0)
            parts.Add($"encoding audio: {string.Join(", ", audioStreams.Select(DescribeAudio))}");
        if (subtitleStreams.Count > 0)
            parts.Add(
                $"converting subtitles: {string.Join(", ", subtitleStreams.Select(DescribeSubtitle))}"
            );

        if (parts.Count == 0)
            return "Encoding";

        string joined = string.Join("; ", parts);
        return char.ToUpperInvariant(joined[0]) + joined[1..];
    }

    private static string DescribeVideo(string stream)
    {
        (string size, string encoder) = Split(Detail(stream));

        string resolution = size;
        int cross = size.IndexOf('x');
        if (cross >= 0 && int.TryParse(size[(cross + 1)..], out int height))
            resolution = $"{height}p";

        if (encoder.Equals("copy", StringComparison.OrdinalIgnoreCase))
            return $"copying video {resolution}";

        string codec = VideoCodecName(encoder);
        return codec.Length switch
        {
            0 => $"encoding video {resolution}",
            _ => $"encoding video {resolution} {codec}",
        };
    }

    private static string VideoCodecName(string encoder)
    {
        if (
            encoder.Contains("265", StringComparison.Ordinal)
            || encoder.Contains("hevc", StringComparison.OrdinalIgnoreCase)
        )
            return "HEVC";
        if (encoder.Contains("264", StringComparison.Ordinal))
            return "H.264";
        if (encoder.Contains("av1", StringComparison.OrdinalIgnoreCase))
            return "AV1";
        if (encoder.Contains("vp9", StringComparison.OrdinalIgnoreCase))
            return "VP9";
        return encoder;
    }

    private static string DescribeAudio(string stream)
    {
        (string language, string codec) = Split(Detail(stream));
        return $"{language} {codec.ToUpperInvariant()}".Trim();
    }

    private static string DescribeSubtitle(string stream)
    {
        (string language, string codec) = Split(Detail(stream));
        string name = codec.Equals("WebVtt", StringComparison.OrdinalIgnoreCase) switch
        {
            true => "WebVTT",
            false => codec.ToUpperInvariant(),
        };
        return $"{language} {name}".Trim();
    }

    private static string Detail(string stream)
    {
        int colon = stream.IndexOf(':');
        return (colon < 0) switch
        {
            true => stream,
            false => stream[(colon + 1)..],
        };
    }

    private static (string Head, string Tail) Split(string detail)
    {
        int split = detail.IndexOf('_');
        return (split < 0) switch
        {
            true => (detail, ""),
            false => (detail[..split], detail[(split + 1)..]),
        };
    }
}
