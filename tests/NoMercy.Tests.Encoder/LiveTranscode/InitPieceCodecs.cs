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
using System.Text;

namespace NoMercy.Tests.Encoder.LiveTranscode;

/// <summary>The CODECS text of a picture, read from the bytes the encoder wrote in the init piece.</summary>
internal static class InitPieceCodecs
{
    private const string MainTier = "main";
    private const string HighTier = "high";

    /// <returns>The text up to and including the level, as in "hvc1.2.4.L120".</returns>
    public static string Read(byte[] initPiece)
    {
        if (FindBox(initPiece, "avcC") is { Length: > 3 } avc)
            return $"avc1.{Convert.ToHexString(avc[1..4])}";

        if (FindBox(initPiece, "hvcC") is { Length: > 12 } hevc)
        {
            int profile = hevc[1] & 0x1F;
            string tier = (hevc[1] & 0x20) == 0 ? "L" : "H";
            return $"hvc1.{profile}.{(profile == 2 ? 4 : 6)}.{tier}{hevc[12]}";
        }

        if (FindBox(initPiece, "av1C") is { Length: > 2 } av1)
        {
            string tier = (av1[2] & 0x80) == 0 ? "M" : "H";
            return $"av01.{av1[1] >> 5}.{av1[1] & 0x1F:D2}{tier}";
        }

        throw new InvalidDataException("The init piece names no known picture codec");
    }

    public static (string Tier, int Level) ReadTierAndLevel(string codecs)
    {
        string[] parts = codecs.Split(',')[0].Split('.');
        return parts[0] switch
        {
            "avc1" => (MainTier, Convert.ToInt32(parts[1][4..], 16)),
            "hvc1" => (parts[3][0] == 'H' ? HighTier : MainTier, ReadNumber(parts[3][1..])),
            "av01" => (parts[2][2] == 'H' ? HighTier : MainTier, ReadNumber(parts[2][..2])),
            _ => throw new InvalidDataException($"No tier and level in \"{codecs}\""),
        };
    }

    private static int ReadNumber(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static byte[]? FindBox(byte[] file, string name)
    {
        int start = file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(name));
        return start < 0 ? null : file[(start + name.Length)..];
    }
}
