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

namespace NoMercy.Tests.Common.MadeFile;

/// <summary>The smallest init pieces and MPEG-TS pieces that name a codec the way ffmpeg writes it.</summary>
public static class MadePieces
{
    private const int MapPid = 0x1000;
    private const int StreamPid = 0x100;

    /// <summary>AVC High, level 3.1.</summary>
    public static byte[] H264High31 => Picture("avc1", Box("avcC", [1, 0x64, 0x00, 0x1F, 0xFF]));

    /// <summary>HEVC Main 10, high tier, level 5.0, constraint byte 0x90.</summary>
    public static byte[] HevcMain10HighTier =>
        Picture("hvc1", Box("hvcC", [1, 0x22, 0x20, 0, 0, 0, 0x90, 0, 0, 0, 0, 0, 150]));

    /// <summary>HEVC, main tier, constraint byte 0xB0; compatibility is the first flag byte.</summary>
    public static byte[] Hevc(byte profile, byte compatibility, byte level) =>
        Picture(
            "hvc1",
            Box("hvcC", [1, profile, compatibility, 0, 0, 0, 0xB0, 0, 0, 0, 0, 0, level])
        );

    /// <summary>AV1 Main, level index 8, main tier, 10 bit.</summary>
    public static byte[] Av1TenBit => Picture("av01", Box("av1C", [0x81, 0x08, 0x40, 0]));

    public static byte[] AacLowComplexity => AacTrack([0x11, 0x90, 0x56, 0xE5, 0x00]);

    public static byte[] AacHighEfficiency => AacTrack([0x13, 0x10, 0x56, 0xE5, 0x98]);

    public static byte[] Eac3 => Init(Box("ec-3", new byte[28]));

    public static byte[] Ac3 => Init(Box("ac-3", new byte[28]));

    public static byte[] TransportStream(int streamType, params byte[] elementaryStream)
    {
        byte[] programTable = [0, 0, 0xB0, 13, 0, 1, 0xC1, 0, 0, 0, 1, 0xF0, 0x00];
        byte[] map = [0, 2, 0xB0, 18, 0, 1, 0xC1, 0, 0, 0xE1, 0, 0xF0, 0];
        byte[] stream = [(byte)streamType, 0xE1, 0x00, 0xF0, 0];
        byte[] packetHeader = [0, 0, 1, 0xE0, 0, 0, 0x80, 0, 0];

        return
        [
            .. Packet(0, [.. programTable, 0, 0, 0, 0]),
            .. Packet(MapPid, [.. map, .. stream, 0, 0, 0, 0]),
            .. Packet(StreamPid, [.. packetHeader, .. elementaryStream]),
        ];
    }

    private static byte[] Packet(int pid, byte[] payload)
    {
        byte[] packet = new byte[188];
        Array.Fill(packet, (byte)0xFF);
        packet[0] = 0x47;
        packet[1] = (byte)(0x40 | (pid >> 8));
        packet[2] = (byte)pid;
        packet[3] = 0x10;
        payload.CopyTo(packet, 4);
        return packet;
    }

    private static byte[] AacTrack(byte[] audioConfig)
    {
        byte[] decoder = [0x40, 0x15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] stream = Descriptor(
            0x03,
            [0, 1, 0, .. Descriptor(0x04, [.. decoder, .. Descriptor(0x05, audioConfig)])]
        );

        return Init(Box("mp4a", [.. new byte[28], .. Box("esds", [0, 0, 0, 0, .. stream])]));
    }

    private static byte[] Picture(string format, byte[] configuration) =>
        Init(Box(format, [.. new byte[78], .. configuration]));

    private static byte[] Init(byte[] sampleEntry)
    {
        byte[] description = Box("stsd", [0, 0, 0, 0, 0, 0, 0, 1, .. sampleEntry]);
        byte[] media = Box("minf", Box("stbl", description));
        byte[] track = Box("trak", [.. Box("tkhd", new byte[84]), .. Box("mdia", media)]);

        return
        [
            .. Box("ftyp", [.. "iso5"u8, 0, 0, 2, 0]),
            .. Box("moov", [.. Box("mvhd", new byte[100]), .. track]),
        ];
    }

    private static byte[] Box(string name, byte[] content)
    {
        byte[] size = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(size, (uint)(content.Length + 8));
        return [.. size, .. Encoding.ASCII.GetBytes(name), .. content];
    }

    private static byte[] Descriptor(byte tag, byte[] content) =>
        [tag, (byte)content.Length, .. content];
}
