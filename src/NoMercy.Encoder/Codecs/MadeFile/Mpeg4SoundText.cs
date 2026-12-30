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

namespace NoMercy.Encoder.Codecs.MadeFile;

/// <summary>The RFC 6381 text of an MPEG-4 sound track, from its <c>esds</c> box.</summary>
internal static class Mpeg4SoundText
{
    private const int FullBoxHeader = 4;
    private const int DecoderConfigFields = 13;
    private const int Mpeg4Audio = 0x40;
    private const int SpectralReplication = 5;
    private const int SyncExtension = 0x2B7;

    public static string? Read(ReadOnlySpan<byte> esds)
    {
        if (esds.Length <= FullBoxHeader)
            return null;

        ReadOnlySpan<byte> stream = Descriptor(esds[FullBoxHeader..], 0x03);
        if (stream.Length < 3)
            return null;

        ReadOnlySpan<byte> decoder = Descriptor(stream[OptionalFieldsEnd(stream)..], 0x04);
        if (decoder.Length < DecoderConfigFields)
            return null;

        return decoder[0] switch
        {
            Mpeg4Audio => ObjectType(Descriptor(decoder[DecoderConfigFields..], 0x05)),
            0x69 or 0x6B => "mp4a.40.34",
            _ => $"mp4a.{decoder[0]:X2}",
        };
    }

    private static int OptionalFieldsEnd(ReadOnlySpan<byte> stream)
    {
        int flags = stream[2];
        int end = 3;
        if ((flags & 0x80) != 0)
            end += 2;
        if ((flags & 0x40) != 0 && end < stream.Length)
            end += 1 + stream[end];
        if ((flags & 0x20) != 0)
            end += 2;

        return Math.Min(end, stream.Length);
    }

    private static ReadOnlySpan<byte> Descriptor(ReadOnlySpan<byte> data, byte tag)
    {
        if (data.Length < 2 || data[0] != tag)
            return default;

        int length = 0;
        int position = 1;
        while (position < data.Length && position <= 4)
        {
            byte part = data[position++];
            length = (length << 7) | (part & 0x7F);
            if ((part & 0x80) == 0)
                break;
        }

        return data.Slice(position, Math.Min(length, data.Length - position));
    }

    private static string? ObjectType(ReadOnlySpan<byte> config)
    {
        if (config.Length < 2)
            return null;

        int type = Bits(config, 0, 5);
        if (type == 31)
            type = 32 + Bits(config, 5, 6);

        return $"mp4a.40.{(SignalsReplication(config) ? SpectralReplication : type)}";
    }

    // An HE-AAC track says it is AAC-LC first and names the extension after it.
    private static bool SignalsReplication(ReadOnlySpan<byte> config)
    {
        for (int i = 16; i + 17 <= config.Length * 8; i++)
            if (
                Bits(config, i, 11) == SyncExtension
                && Bits(config, i + 11, 5) == SpectralReplication
            )
                return Bits(config, i + 16, 1) == 1;

        return false;
    }

    private static int Bits(ReadOnlySpan<byte> data, int start, int count)
    {
        int value = 0;
        for (int i = start; i < start + count; i++)
        {
            int bit = i / 8 < data.Length ? (data[i / 8] >> (7 - i % 8)) & 1 : 0;
            value = (value << 1) | bit;
        }

        return value;
    }
}
