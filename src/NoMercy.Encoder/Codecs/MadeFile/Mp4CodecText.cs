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

using System.Buffers.Binary;
using System.Text;

namespace NoMercy.Encoder.Codecs.MadeFile;

/// <summary>The RFC 6381 text of the track that an fMP4 init piece describes.</summary>
internal static class Mp4CodecText
{
    private const int BoxHeader = 8;
    private const int SampleDescriptionHeader = 8;
    private const int PictureEntryFields = 78;
    private const int SoundEntryFields = 28;

    private static readonly string[] SampleTablePath =
    [
        "moov",
        "trak",
        "mdia",
        "minf",
        "stbl",
        "stsd",
    ];

    public static string? Read(ReadOnlySpan<byte> initPiece)
    {
        ReadOnlySpan<byte> box = initPiece;
        foreach (string name in SampleTablePath)
            box = Find(box, name);

        if (box.Length < SampleDescriptionHeader + BoxHeader)
            return null;

        ReadOnlySpan<byte> entry = box[SampleDescriptionHeader..];
        string format = Encoding.ASCII.GetString(entry.Slice(4, 4));

        return format switch
        {
            "avc1" or "avc3" => Avc(format, Child(entry, PictureEntryFields, "avcC")),
            "hvc1" or "hev1" => Hevc(format, Child(entry, PictureEntryFields, "hvcC")),
            "dvh1" or "dvhe" => DolbyVision(format, entry),
            "av01" => Av1(Child(entry, PictureEntryFields, "av1C")),
            "vp09" => Vp9(Child(entry, PictureEntryFields, "vpcC")),
            "mp4a" => Mpeg4SoundText.Read(Child(entry, SoundEntryFields, "esds")),
            "ac-3" or "ec-3" or "fLaC" or "alac" or "mlpa" => format,
            "dtsc" or "dtsh" or "dtse" or "dtsl" => format,
            "Opus" => "opus",
            ".mp3" => "mp4a.40.34",
            _ => null,
        };
    }

    private static ReadOnlySpan<byte> Find(ReadOnlySpan<byte> boxes, string name)
    {
        while (boxes.Length >= BoxHeader)
        {
            uint size = BinaryPrimitives.ReadUInt32BigEndian(boxes);
            if (size < BoxHeader || size > boxes.Length)
                return default;
            if (Encoding.ASCII.GetString(boxes.Slice(4, 4)) == name)
                return boxes[BoxHeader..(int)size];

            boxes = boxes[(int)size..];
        }

        return default;
    }

    private static ReadOnlySpan<byte> Child(ReadOnlySpan<byte> entry, int fields, string name)
    {
        uint size = BinaryPrimitives.ReadUInt32BigEndian(entry);
        int start = BoxHeader + fields;
        return size > entry.Length || size < start ? default : Find(entry[start..(int)size], name);
    }

    private static string? Avc(string format, ReadOnlySpan<byte> configuration) =>
        configuration.Length < 4
            ? null
            : $"{format}.{Convert.ToHexString(configuration.Slice(1, 3))}";

    private static string? Hevc(string format, ReadOnlySpan<byte> configuration) =>
        configuration.Length < 1 ? null : HevcCodecText.Format(format, configuration[1..]);

    private static string? DolbyVision(string format, ReadOnlySpan<byte> entry)
    {
        ReadOnlySpan<byte> configuration = Child(entry, PictureEntryFields, "dvcC");
        if (configuration.IsEmpty)
            configuration = Child(entry, PictureEntryFields, "dvvC");
        if (configuration.Length < 4)
            return null;

        int profile = configuration[2] >> 1;
        int level = ((configuration[2] & 1) << 5) | (configuration[3] >> 3);
        return $"{format}.{profile:D2}.{level:D2}";
    }

    private static string? Av1(ReadOnlySpan<byte> configuration)
    {
        if (configuration.Length < 3)
            return null;

        string tier = (configuration[2] & 0x80) == 0 ? "M" : "H";
        int bitDepth =
            (configuration[2] & 0x40) == 0 ? 8
            : (configuration[2] & 0x20) == 0 ? 10
            : 12;
        return $"av01.{configuration[1] >> 5}.{configuration[1] & 0x1F:D2}{tier}.{bitDepth:D2}";
    }

    private static string? Vp9(ReadOnlySpan<byte> configuration) =>
        configuration.Length < 7
            ? null
            : $"vp09.{configuration[4]:D2}.{configuration[5]:D2}.{configuration[6] >> 4:D2}";
}
