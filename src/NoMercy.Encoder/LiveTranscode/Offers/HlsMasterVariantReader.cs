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
using NoMercy.Database.Models.Media;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>
/// Reads what a master playlist states about its variants, for the offer. Unlike
/// <see cref="HlsMasterMediaInfoReader"/> it leaves a value empty when the text does not prove it.
/// </summary>
public static partial class HlsMasterVariantReader
{
    private const string AtmosMark = "JOC";
    private const int Iso6392Length = 3;

    /// <returns>One entry per picture playlist, in the order of the file. Empty when the text is no master.</returns>
    public static List<HlsMasterVariant> Read(string? masterText)
    {
        string[] lines = masterText?.Split('\n', StringSplitOptions.TrimEntries) ?? [];
        if (lines.Length == 0 || !lines[0].StartsWith("#EXTM3U", StringComparison.Ordinal))
            return [];

        ILookup<string, HlsMasterSound> soundGroups = ReadSoundGroups(lines);
        List<HlsMasterVariant> variants = [];
        for (int i = 0; i < lines.Length; i++)
        {
            if (
                !lines[i]
                    .StartsWith(HlsMasterMediaInfoReader.StreamInfTag, StringComparison.Ordinal)
            )
                continue;

            string? uri = lines.Skip(i + 1).FirstOrDefault(line => line is not ("" or ['#', ..]));
            if (uri is not null)
                variants.Add(ReadVariant(uri, lines[i], soundGroups));
        }

        // A master lists the same picture once per sound group.
        return [.. variants.GroupBy(variant => variant.Uri).Select(JoinSoundGroups)];
    }

    private static HlsMasterVariant JoinSoundGroups(IGrouping<string, HlsMasterVariant> variants) =>
        variants.First() with
        {
            TotalKbps = variants.Max(variant => variant.TotalKbps),
            Sound = [.. variants.SelectMany(variant => variant.Sound).Distinct()],
        };

    private static HlsMasterVariant ReadVariant(
        string uri,
        string line,
        ILookup<string, HlsMasterSound> soundGroups
    )
    {
        Dictionary<string, string> attributes = HlsMasterMediaInfoReader.ParseAttributes(
            CommaFrameRateRegex()
                .Replace(line[HlsMasterMediaInfoReader.StreamInfTag.Length..], "$1.$2")
        );
        string[] codecs =
            attributes.GetValueOrDefault("CODECS")?.Split(',', StringSplitOptions.TrimEntries)
            ?? [];
        string? videoTag = codecs.FirstOrDefault(codec =>
            HlsMasterMediaInfoReader.TryMapVideoCodec(codec, out _, out _)
        );
        List<HlsMasterSound> sound = attributes.TryGetValue("AUDIO", out string? groupId)
            ? [.. soundGroups[groupId]]
            : ReadSoundInPicture(codecs);

        return new()
        {
            Uri = uri,
            CodecTag = videoTag,
            TotalKbps = HlsMasterMediaInfoReader.ReadBitrateKbps(attributes)
                is > 0
                    and <= int.MaxValue
                    and long kbps
                ? Convert.ToInt32(kbps)
                : null,
            Video = ReadVideo(attributes, videoTag),
            Sound = sound,
        };
    }

    private static VideoFacts ReadVideo(Dictionary<string, string> attributes, string? videoTag)
    {
        string? codec = null;
        if (videoTag is not null)
            HlsMasterMediaInfoReader.TryMapVideoCodec(videoTag, out codec, out _);

        bool hasSize = HlsMasterMediaInfoReader.TryParseResolution(
            attributes.GetValueOrDefault("RESOLUTION") ?? "",
            out int width,
            out int height
        );
        bool hasRate = double.TryParse(
            attributes.GetValueOrDefault("FRAME-RATE"),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out double frameRate
        );
        return new()
        {
            Codec = codec is null ? null : SourceFactsReader.VideoCodecName(codec),
            Width = hasSize ? width : null,
            Height = hasSize ? height : null,
            FrameRate = hasRate && frameRate > 0 ? frameRate : null,
            BitDepth = videoTag is null ? null : ReadBitDepth(videoTag),
            Range = ReadRange(attributes.GetValueOrDefault("VIDEO-RANGE"), codec),
        };
    }

    // PQ is HDR10, HDR10+ or Dolby Vision. HDR on H.264 is an error of an older writer.
    private static string? ReadRange(string? videoRange, string? codec) =>
        videoRange switch
        {
            "SDR" => "sdr",
            "HLG" when codec is not "h264" => "hlg",
            _ => null,
        };

    // HEVC Main 10 and AVC High 10 allow 8-bit too, so those tags prove nothing.
    private static int? ReadBitDepth(string videoTag)
    {
        string[] parts = videoTag.ToLowerInvariant().Split('.');
        return parts switch
        {
            [
                "avc1"
                or "avc3",
                ['4', '2', ..]
                or ['4', 'd', ..]
                or ['5', '8', ..]
                or ['6', '4', ..],
            ] => 8,
            ["hvc1" or "hev1", "1", ..] => 8,
            ["av01" or "vp09", _, _, "08", ..] => 8,
            ["av01" or "vp09", _, _, "10", ..] => 10,
            ["av01" or "vp09", _, _, "12", ..] => 12,
            _ => null,
        };
    }

    private static List<HlsMasterSound> ReadSoundInPicture(string[] codecs) =>
        [
            .. codecs
                .Select(SoundCodecName)
                .OfType<string>()
                .Select(codec => new HlsMasterSound(Uri: null, new() { Codec = codec })),
        ];

    private static ILookup<string, HlsMasterSound> ReadSoundGroups(string[] lines)
    {
        Dictionary<string, string?> groupCodecs = HlsMasterMediaInfoReader.ReadAudioGroupCodecs(
            lines
        );
        return lines
            .Where(line =>
                line.StartsWith(HlsMasterMediaInfoReader.MediaTag, StringComparison.Ordinal)
            )
            .Select(line =>
                HlsMasterMediaInfoReader.ParseAttributes(
                    line[HlsMasterMediaInfoReader.MediaTag.Length..]
                )
            )
            .Where(attributes =>
                attributes.GetValueOrDefault("TYPE") is "AUDIO"
                && attributes.ContainsKey("GROUP-ID")
            )
            .ToLookup(
                attributes => attributes["GROUP-ID"],
                attributes => new HlsMasterSound(
                    attributes.GetValueOrDefault("URI"),
                    ReadSound(attributes, groupCodecs.GetValueOrDefault(attributes["GROUP-ID"]))
                )
            );
    }

    private static SoundFacts ReadSound(Dictionary<string, string> attributes, string? codec)
    {
        string[] channels = attributes.GetValueOrDefault("CHANNELS")?.Split('/') ?? [];
        // Before /JOC stands the number of sound objects, not of channels.
        bool isAtmos = channels.Contains(AtmosMark);
        bool hasCount = int.TryParse(
            channels.FirstOrDefault(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int count
        );
        string? language = attributes.GetValueOrDefault("LANGUAGE");
        return new()
        {
            Codec = codec is null ? null : SourceFactsReader.SoundCodecName(codec),
            Version = isAtmos ? "joc" : null,
            Channels = hasCount && count > 0 && !isAtmos ? count : null,
            Language = language is { Length: Iso6392Length } and not "und" ? language : null,
        };
    }

    private static string? SoundCodecName(string codecTag) =>
        HlsMasterMediaInfoReader.TryMapAudioCodec(codecTag, out string? codec) && codec is not null
            ? SourceFactsReader.SoundCodecName(codec)
            : null;

    // Older masters write the rate with a decimal comma, which also hides the next attribute.
    [GeneratedRegex(
        @"(?<=(?:^|,)FRAME-RATE=)(\d+),(\d+)(?=,|$)",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex CommaFrameRateRegex();
}
