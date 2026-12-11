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

namespace NoMercy.Tests.Encoder.PostProcess;

internal static class FontFixtures
{
    public static byte[] NameTable(params (ushort Platform, ushort NameId, string Value)[] names)
    {
        using MemoryStream strings = new();
        List<(ushort Platform, ushort NameId, int Length, int Offset)> records = [];
        foreach ((ushort platform, ushort nameId, string value) in names)
        {
            byte[] bytes = platform switch
            {
                3 or 0 => Encoding.BigEndianUnicode.GetBytes(value),
                _ => Encoding.Latin1.GetBytes(value),
            };
            records.Add((platform, nameId, bytes.Length, (int)strings.Length));
            strings.Write(bytes);
        }

        int stringOffset = 6 + (12 * records.Count);
        byte[] table = new byte[stringOffset + (int)strings.Length];
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), (ushort)records.Count);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), (ushort)stringOffset);
        for (int i = 0; i < records.Count; i++)
        {
            Span<byte> record = table.AsSpan(6 + (12 * i), 12);
            BinaryPrimitives.WriteUInt16BigEndian(record, records[i].Platform);
            BinaryPrimitives.WriteUInt16BigEndian(record[6..], records[i].NameId);
            BinaryPrimitives.WriteUInt16BigEndian(record[8..], (ushort)records[i].Length);
            BinaryPrimitives.WriteUInt16BigEndian(record[10..], (ushort)records[i].Offset);
        }
        strings.ToArray().CopyTo(table, stringOffset);
        return table;
    }

    public static byte[] Sfnt(
        uint signature,
        params (ushort Platform, ushort NameId, string Value)[] names
    )
    {
        byte[] table = NameTable(names);
        byte[] file = new byte[28 + table.Length];
        BinaryPrimitives.WriteUInt32BigEndian(file, signature);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(4), 1);
        Encoding.ASCII.GetBytes("name").CopyTo(file, 12);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(20), 28);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(24), (uint)table.Length);
        table.CopyTo(file, 28);
        return file;
    }

    public static byte[] Ttf(params (ushort Platform, ushort NameId, string Value)[] names) =>
        Sfnt(0x00010000, names);

    public static byte[] Otf(params (ushort Platform, ushort NameId, string Value)[] names) =>
        Sfnt(0x4F54544F, names);

    public static byte[] Collection(params byte[][] faces)
    {
        int headerLength = 12 + (4 * faces.Length);
        using MemoryStream body = new();
        byte[] header = new byte[headerLength];
        Encoding.ASCII.GetBytes("ttcf").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), (uint)faces.Length);
        int cursor = headerLength;
        for (int i = 0; i < faces.Length; i++)
        {
            byte[] face = (byte[])faces[i].Clone();
            BinaryPrimitives.WriteUInt32BigEndian(face.AsSpan(20), (uint)(cursor + 28));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12 + (4 * i)), (uint)cursor);
            body.Write(face);
            cursor += face.Length;
        }
        return [.. header, .. body.ToArray()];
    }
}
