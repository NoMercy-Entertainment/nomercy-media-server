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
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>
/// Reads the playback facts of a file from raw ffprobe output. A value that ffprobe
/// does not state stays null; <c>MediaInfo</c> fills such values in, so it is no source here.
/// </summary>
public static class SourceFactsReader
{
    private const double H264LevelScale = 10;
    private const double HevcLevelScale = 30;

    private static readonly Dictionary<string, string> VideoCodecs = new()
    {
        ["h264"] = "H264",
        ["hevc"] = "H265",
        ["vp9"] = "Vp9",
        ["av1"] = "Av1",
        ["vp8"] = "Vp8",
        ["vvc"] = "Vvc",
        ["mpeg2video"] = "Mpeg2",
        ["vc1"] = "Vc1",
        ["mpeg4"] = "Mpeg4",
        ["h263"] = "H263",
        ["prores"] = "ProRes",
    };

    private static readonly Dictionary<string, string> SoundCodecs = new()
    {
        ["aac"] = "Aac",
        ["flac"] = "Flac",
        ["opus"] = "Opus",
        ["ac3"] = "Ac3",
        ["eac3"] = "Eac3",
        ["mp3"] = "Mp3",
        ["vorbis"] = "Vorbis",
        ["truehd"] = "TrueHd",
        ["dts"] = "Dts",
        ["alac"] = "Alac",
        ["mp2"] = "Mp2",
        ["ac4"] = "Ac4",
        ["wmav2"] = "Wma",
        ["wmapro"] = "Wma",
    };

    private static readonly Dictionary<string, string> SoundVersions = new()
    {
        ["LC"] = "lc",
        ["HE-AAC"] = "he",
        ["HE-AACv2"] = "he_v2",
        ["xHE-AAC"] = "xhe",
        ["DTS"] = "core",
        ["DTS-HD HRA"] = "hra",
        ["DTS-HD MA"] = "hd_ma",
        ["DTS-HD MA + DTS:X"] = "x",
        ["DTS-HD MA + DTS:X IMAX"] = "x",
        ["Dolby Digital Plus + Dolby Atmos"] = "joc",
        ["Dolby TrueHD + Dolby Atmos"] = "atmos",
    };

    public static string VideoCodecName(string ffprobeName) =>
        VideoCodecs.GetValueOrDefault(ffprobeName, "Other");

    public static string SoundCodecName(string ffprobeName) =>
        ffprobeName.StartsWith("pcm_", StringComparison.Ordinal)
            ? "Pcm"
            : SoundCodecs.GetValueOrDefault(ffprobeName, "Other");

    /// <returns>The facts of the first real picture, or null when there is none.</returns>
    public static VideoFacts? ReadVideo(JObject ffprobe)
    {
        JToken? stream = Streams(ffprobe, "video")
            .FirstOrDefault(video => video["disposition"]?.Value<int?>("attached_pic") != 1);
        if (stream is null)
            return null;

        string? codec = Text(stream, "codec_name");
        string? pixelFormat = Text(stream, "pix_fmt");
        JToken? dolbyVision = DolbyVisionRecord(stream);
        VideoFacts facts = new()
        {
            Codec = codec is null ? null : VideoCodecName(codec),
            Profile = Text(stream, "profile"),
            Level = ReadLevel(codec, stream.Value<int?>("level")),
            Width = Positive(stream, "width"),
            Height = Positive(stream, "height"),
            FrameRate = ReadFrameRate(Text(stream, "avg_frame_rate")),
            BitDepth = ReadBitDepth(pixelFormat),
            Chroma = ReadChroma(pixelFormat),
            Range = dolbyVision is null ? ReadRange(Text(stream, "color_transfer")) : "dolbyvision",
            HdrVersion = ReadDolbyVisionVersion(dolbyVision),
            Interlaced = ReadInterlaced(Text(stream, "field_order")),
            BitrateKbps = ReadKbps(stream),
        };
        return WithDisplaySize(facts, stream);
    }

    private static VideoFacts WithDisplaySize(VideoFacts facts, JToken stream)
    {
        if (facts is not { Width: { } width, Height: { } height })
            return facts;

        double pixelShape = ReadRatio(Text(stream, "sample_aspect_ratio"), ':') ?? 1;
        int shownWidth = Convert.ToInt32(width * pixelShape);
        bool isOnItsSide = Math.Abs(MediaAnalyzer.ParseRotation(stream) % 180) == 90;
        (int displayWidth, int displayHeight) = isOnItsSide
            ? (height, shownWidth)
            : (shownWidth, height);
        return displayWidth == width && displayHeight == height
            ? facts
            : facts with
            {
                DisplayWidth = displayWidth,
                DisplayHeight = displayHeight,
            };
    }

    public static List<SoundFacts> ReadSound(JObject ffprobe) =>
        [
            .. Streams(ffprobe, "audio")
                .Select(stream =>
                {
                    string? codec = Text(stream, "codec_name");
                    return new SoundFacts
                    {
                        Codec = codec is null ? null : SoundCodecName(codec),
                        Version = SoundVersions.GetValueOrDefault(Text(stream, "profile") ?? ""),
                        Channels = Positive(stream, "channels"),
                        SampleRateHz = Positive(stream, "sample_rate"),
                        BitDepth = ReadSoundBitDepth(stream),
                        BitrateKbps = ReadKbps(stream),
                        Language = ReadLanguage(stream),
                    };
                }),
        ];

    public static int? ReadTotalKbps(JObject ffprobe) =>
        ffprobe["format"] is { } format ? ReadKbps(format) : null;

    private static IEnumerable<JToken> Streams(JObject ffprobe, string type) =>
        ffprobe["streams"]?.Where(stream => Text(stream, "codec_type") == type) ?? [];

    private static string? Text(JToken token, string name) =>
        token.Value<string>(name) is { Length: > 0 } text ? text : null;

    private static int? Positive(JToken token, string name) =>
        int.TryParse(
            Text(token, name),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int number
        )
        && number > 0
            ? number
            : null;

    private static int? ReadKbps(JToken token) =>
        Positive(token, "bit_rate") is { } bitsPerSecond && bitsPerSecond >= 1000
            ? bitsPerSecond / 1000
            : null;

    private static double? ReadFrameRate(string? fraction) =>
        ReadRatio(fraction, '/') is { } rate ? Math.Round(rate, 3) : null;

    private static double? ReadRatio(string? ratio, char separator)
    {
        string[] parts = ratio?.Split(separator) ?? [];
        bool isRatio =
            parts.Length == 2
            && int.TryParse(parts[0], out int top)
            && int.TryParse(parts[1], out int bottom)
            && top > 0
            && bottom > 0;
        if (!isRatio)
            return null;

        return double.Parse(parts[0], CultureInfo.InvariantCulture)
            / double.Parse(parts[1], CultureInfo.InvariantCulture);
    }

    private static int? ReadBitDepth(string? pixelFormat)
    {
        if (pixelFormat is null)
            return null;
        if (pixelFormat.Contains("p10", StringComparison.Ordinal) || pixelFormat is "p010le")
            return 10;
        if (pixelFormat.Contains("p12", StringComparison.Ordinal))
            return 12;
        return
            pixelFormat
                is "yuv420p"
                    or "yuvj420p"
                    or "nv12"
                    or "yuv422p"
                    or "yuvj422p"
                    or "yuv444p"
                    or "yuvj444p"
            ? 8
            : null;
    }

    private static string? ReadChroma(string? pixelFormat)
    {
        if (pixelFormat is "nv12" or "p010le")
            return "420";

        string digits = pixelFormat?.Replace("yuvj", "yuv", StringComparison.Ordinal) ?? "";
        return digits.Length >= 6 && digits.StartsWith("yuv", StringComparison.Ordinal)
            ? digits[3..6] switch
            {
                "420" => "420",
                "422" => "422",
                "444" => "444",
                _ => null,
            }
            : null;
    }

    private static string? ReadRange(string? transfer) =>
        transfer switch
        {
            "smpte2084" => "hdr10",
            "arib-std-b67" => "hlg",
            "bt709" or "smpte170m" or "bt470m" or "bt470bg" or "iec61966-2-1" => "sdr",
            "bt2020-10" or "bt2020-12" => "sdr",
            _ => null,
        };

    private static bool? ReadInterlaced(string? fieldOrder) =>
        fieldOrder switch
        {
            "progressive" => false,
            "tt" or "bb" or "tb" or "bt" => true,
            _ => null,
        };

    private static string? ReadLevel(string? codec, int? level)
    {
        double? scale = codec switch
        {
            "h264" => H264LevelScale,
            "hevc" => HevcLevelScale,
            _ => null,
        };
        return level is > 0 ? (level / scale)?.ToString("0.0", CultureInfo.InvariantCulture) : null;
    }

    private static JToken? DolbyVisionRecord(JToken stream) =>
        stream["side_data_list"]
            ?.FirstOrDefault(entry =>
                Text(entry, "side_data_type")?.StartsWith("DOVI", StringComparison.Ordinal) == true
            );

    private static string? ReadDolbyVisionVersion(JToken? record)
    {
        int? profile = record?.Value<int?>("dv_profile");
        int? compatibility = record?.Value<int?>("dv_bl_signal_compatibility_id");
        return profile == 8 && compatibility is > 0
            ? $"8.{compatibility}"
            : profile?.ToString(CultureInfo.InvariantCulture);
    }

    private static int? ReadSoundBitDepth(JToken stream)
    {
        int? bits = Positive(stream, "bits_per_raw_sample") ?? Positive(stream, "bits_per_sample");
        return bits is 16 or 24 or 32 ? bits : null;
    }

    private static string? ReadLanguage(JToken stream)
    {
        string? language = stream["tags"] is { } tags ? Text(tags, "language") : null;
        return language is "und" ? null : language;
    }
}
