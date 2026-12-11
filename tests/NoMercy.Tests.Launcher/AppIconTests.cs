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
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher;

/// <summary>
/// An .ico with one size is scaled by Windows to every other size. Entries below
/// 256 are bitmaps: browsers draw a generic icon when every entry is PNG.
/// </summary>
public sealed class AppIconTests
{
    private const int BitmapHeaderBytes = 40;

    [Theory]
    [InlineData("assets/icons/icon.ico")]
    [InlineData("src/NoMercy.Setup/Resources/favicon.ico")]
    public void Icon_HoldsEverySize_WithOnlyTheLargestAsPng(string path)
    {
        byte[] icon = File.ReadAllBytes(RepoPaths.At(path.Split('/')));
        List<string> stored = [];

        for (
            int index = 0;
            index < BinaryPrimitives.ReadUInt16LittleEndian(icon.AsSpan(4));
            index++
        )
        {
            ReadOnlySpan<byte> entry = icon.AsSpan(6 + index * 16, 16);
            int size = entry[0] switch
            {
                0 => 256,
                _ => entry[0],
            };
            ReadOnlySpan<byte> picture = icon.AsSpan(
                BinaryPrimitives.ReadInt32LittleEndian(entry[12..]),
                BinaryPrimitives.ReadInt32LittleEndian(entry[8..])
            );
            bool isBitmap =
                BinaryPrimitives.ReadInt32LittleEndian(picture) == BitmapHeaderBytes
                && BinaryPrimitives.ReadInt32LittleEndian(picture[4..]) == size;
            bool isPng = picture.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]);
            string kind = true switch
            {
                _ when isBitmap => "bitmap",
                _ when isPng => "png",
                _ => "unknown",
            };
            stored.Add($"{size} {kind}");
        }

        stored
            .Should()
            .Equal(
                "16 bitmap",
                "20 bitmap",
                "24 bitmap",
                "32 bitmap",
                "40 bitmap",
                "48 bitmap",
                "64 bitmap",
                "256 png"
            );
    }
}
