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

using System.Text;

namespace NoMercy.Encoder.Codecs.MadeFile;

/// <summary>The RFC 6381 text of the track that an MPEG-TS piece carries.</summary>
internal static class TransportStreamCodecText
{
    private const int PrivateData = 0x06;
    private const int H264SequenceSet = 7;
    private const int HevcSequenceSet = 33;

    public static string? Read(ReadOnlySpan<byte> piece)
    {
        ElementaryStream? stream = TransportStreamPayload.FirstStream(piece);

        return stream?.Type switch
        {
            0x1B => H264(stream.Data),
            0x24 => Hevc(stream.Data),
            0x0F => Adts(stream.Data),
            0x03 or 0x04 => "mp4a.40.34",
            0x81 => "ac-3",
            0x87 => "ec-3",
            PrivateData => Described(stream.Descriptors),
            _ => null,
        };
    }

    private static string? H264(ReadOnlySpan<byte> data)
    {
        for (int start = NextUnit(data, 0); start >= 0; start = NextUnit(data, start))
            if (start + 4 <= data.Length && (data[start] & 0x1F) == H264SequenceSet)
                return $"avc1.{Convert.ToHexString(data.Slice(start + 1, 3))}";

        return null;
    }

    private static string? Hevc(ReadOnlySpan<byte> data)
    {
        for (int start = NextUnit(data, 0); start >= 0; start = NextUnit(data, start))
        {
            if (start >= data.Length || ((data[start] >> 1) & 0x3F) != HevcSequenceSet)
                continue;

            // Two bytes of unit header and one of set ids stand before profile, tier and level.
            byte[] set = Unescaped(data[start..], 3 + HevcCodecText.ProfileTierLevelLength);
            return set.Length > 3 ? HevcCodecText.Format("hvc1", set.AsSpan(3)) : null;
        }

        return null;
    }

    /// <returns>Where the unit after the next start code begins, or -1.</returns>
    private static int NextUnit(ReadOnlySpan<byte> data, int from)
    {
        int found = data[from..].IndexOf<byte>([0, 0, 1]);
        return found < 0 ? -1 : from + found + 3;
    }

    private static byte[] Unescaped(ReadOnlySpan<byte> unit, int length)
    {
        List<byte> bytes = [];
        for (int i = 0; i < unit.Length && bytes.Count < length; i++)
        {
            bool isEscape = i >= 2 && unit[i] == 3 && unit[i - 1] == 0 && unit[i - 2] == 0;
            if (!isEscape)
                bytes.Add(unit[i]);
        }

        return [.. bytes];
    }

    private static string? Adts(ReadOnlySpan<byte> data) =>
        data.Length > 2 && data[0] == 0xFF && (data[1] & 0xF0) == 0xF0
            ? $"mp4a.40.{(data[2] >> 6) + 1}"
            : null;

    private static string? Described(ReadOnlySpan<byte> descriptors)
    {
        while (descriptors.Length >= 2)
        {
            int length = Math.Min(descriptors[1], descriptors.Length - 2);
            string? codec = descriptors[0] switch
            {
                0x6A => "ac-3",
                0x7A => "ec-3",
                0x05 => Registered(descriptors.Slice(2, length)),
                _ => null,
            };
            if (codec is not null)
                return codec;

            descriptors = descriptors[(2 + length)..];
        }

        return null;
    }

    private static string? Registered(ReadOnlySpan<byte> registration) =>
        Encoding.ASCII.GetString(registration) switch
        {
            "Opus" => "opus",
            "AC-3" => "ac-3",
            "EAC3" => "ec-3",
            _ => null,
        };
}
