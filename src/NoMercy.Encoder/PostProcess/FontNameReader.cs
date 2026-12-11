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
using System.IO.Compression;
using System.Text;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Encoder.PostProcess;

/// <summary>
/// Reads the family (1), full (4) and typographic family (16) names from a font's
/// name table, lowercased. Same set the web player's font-names.ts matches against.
/// The bytes are untrusted: every offset and length is checked against the buffer and
/// the counts are capped. Never throws: unreadable bytes give an empty list.
/// </summary>
public static class FontNameReader
{
    private const uint WoffSignature = 0x774F4646;
    private const uint TtcSignature = 0x74746366;

    internal const int MaxFacesPerCollection = 256;
    internal const int MaxTablesPerFont = 512;
    internal const int MaxNameRecords = 8192;
    internal const int MaxNameTableBytes = 1024 * 1024;
    public const long MaxFontFileBytes = 64L * 1024 * 1024;

    public static IReadOnlyList<string> ReadNames(byte[] data)
    {
        try
        {
            SortedSet<string> names = new(StringComparer.Ordinal);
            if (data.Length < 12)
                return [];

            uint signature = BinaryPrimitives.ReadUInt32BigEndian(data);
            if (signature == TtcSignature)
            {
                uint count = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8));
                for (int i = 0; i < count && i < MaxFacesPerCollection; i++)
                {
                    long slot = 12 + (4L * i);
                    if (slot + 4 > data.Length)
                        break;
                    long offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)slot));
                    AddSfntNames(data, offset, names);
                }
            }
            else if (signature == WoffSignature)
                AddWoffNames(data, names);
            else
                AddSfntNames(data, 0, names);

            return [.. names];
        }
        catch (Exception ex)
        {
            Logger.Debug($"[FontNameReader] unreadable font ({ex.GetType().Name}: {ex.Message})");
            return [];
        }
    }

    private static void AddSfntNames(byte[] data, long fontOffset, SortedSet<string> names)
    {
        if (fontOffset + 12 > data.Length)
            return;

        int tableCount = Math.Min(
            (int)BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan((int)fontOffset + 4)),
            MaxTablesPerFont
        );
        for (int i = 0; i < tableCount; i++)
        {
            long record = fontOffset + 12 + (16L * i);
            if (record + 16 > data.Length)
                return;
            if (Encoding.ASCII.GetString(data, (int)record, 4) != "name")
                continue;

            long offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)record + 8));
            long length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)record + 12));
            if (length > MaxNameTableBytes || offset + length > data.Length)
                return;

            AddNameTableNames(data.AsSpan((int)offset, (int)length), names);
            return;
        }
    }

    private static void AddWoffNames(byte[] data, SortedSet<string> names)
    {
        int tableCount = Math.Min(
            (int)BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(12)),
            MaxTablesPerFont
        );
        for (int i = 0; i < tableCount; i++)
        {
            long record = 44 + (20L * i);
            if (record + 20 > data.Length)
                return;
            if (Encoding.ASCII.GetString(data, (int)record, 4) != "name")
                continue;

            long offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)record + 4));
            long compressed = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)record + 8));
            long original = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)record + 12));
            if (
                original > MaxNameTableBytes
                || compressed > original
                || offset + compressed > data.Length
            )
                return;

            if (compressed == original)
            {
                AddNameTableNames(data.AsSpan((int)offset, (int)compressed), names);
                return;
            }

            using MemoryStream source = new(data, (int)offset, (int)compressed);
            using ZLibStream zlib = new(source, CompressionMode.Decompress);
            byte[] table = new byte[original];
            zlib.ReadExactly(table);
            AddNameTableNames(table, names);
            return;
        }
    }

    private static void AddNameTableNames(ReadOnlySpan<byte> table, SortedSet<string> names)
    {
        if (table.Length < 6)
            return;

        int count = Math.Min((int)BinaryPrimitives.ReadUInt16BigEndian(table[2..]), MaxNameRecords);
        int stringOffset = BinaryPrimitives.ReadUInt16BigEndian(table[4..]);
        for (int i = 0; i < count; i++)
        {
            int record = 6 + (12 * i);
            if (record + 12 > table.Length)
                return;

            ushort platform = BinaryPrimitives.ReadUInt16BigEndian(table[record..]);
            ushort nameId = BinaryPrimitives.ReadUInt16BigEndian(table[(record + 6)..]);
            if (nameId is not (1 or 4 or 16))
                continue;

            int length = BinaryPrimitives.ReadUInt16BigEndian(table[(record + 8)..]);
            int start = stringOffset + BinaryPrimitives.ReadUInt16BigEndian(table[(record + 10)..]);
            if (start + length > table.Length)
                continue;

            ReadOnlySpan<byte> raw = table.Slice(start, length);
            string value = platform switch
            {
                0 or 3 => Encoding.BigEndianUnicode.GetString(raw),
                _ => Encoding.Latin1.GetString(raw),
            };

            value = value.Replace("\0", "").Trim().ToLowerInvariant();
            if (value.Length > 0)
                names.Add(value);
        }
    }
}
