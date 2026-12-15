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
using NoMercy.Encoder.PostProcess;
using NoMercy.Tests.Common;

namespace NoMercy.Tests.Encoder.PostProcess;

public class FontNameReaderTests
{
    [Fact]
    public void ReadNames_Ttf_ReturnsFamilyAndTypographicFamilyFromWindowsAndMacRecords()
    {
        byte[] font = FontFixtures.Ttf(
            (3, 1, "Made Up Sans"),
            (3, 2, "Bold"),
            (3, 6, "MadeUpSans-Bold"),
            (3, 16, "Made Up Typographic"),
            (1, 1, "Made Up Mac")
        );

        FontNameReader
            .ReadNames(font)
            .Should()
            .BeEquivalentTo("made up sans", "made up typographic", "made up mac");
    }

    [Fact]
    public void ReadNames_Otf_ReturnsFamily()
    {
        byte[] font = FontFixtures.Otf((3, 1, "Made Up Serif"));

        FontNameReader.ReadNames(font).Should().Equal("made up serif");
    }

    [Fact]
    public void ReadNames_CollectionWithTwoFaces_ReturnsNamesOfEveryFace()
    {
        byte[] collection = FontFixtures.Collection(
            FontFixtures.Ttf((3, 1, "Face One")),
            FontFixtures.Ttf((3, 1, "Face Two"))
        );

        FontNameReader.ReadNames(collection).Should().BeEquivalentTo("face one", "face two");
    }

    [Fact]
    public void ReadNames_SameNameInDifferentCase_ReturnsItOnce()
    {
        byte[] font = FontFixtures.Ttf((3, 1, "Made Up"), (1, 1, "MADE UP"));

        FontNameReader.ReadNames(font).Should().Equal("made up");
    }

    [Fact]
    public void ReadNames_NameRecordsWithOtherIds_AreIgnored()
    {
        byte[] font = FontFixtures.Ttf((3, 0, "Copyright Line"), (3, 6, "PostScript-Name"));

        FontNameReader.ReadNames(font).Should().BeEmpty();
    }

    [Fact]
    public void ReadNames_TruncatedFile_ReturnsEmptyWithoutThrowing()
    {
        byte[] font = FontFixtures.Ttf((3, 1, "Made Up Sans"));

        FontNameReader.ReadNames(font[..40]).Should().BeEmpty();
    }

    [Fact]
    public void ReadNames_NotAFont_ReturnsEmpty()
    {
        FontNameReader.ReadNames([0x00, 0x01]).Should().BeEmpty();
        FontNameReader.ReadNames(new byte[64]).Should().BeEmpty();
    }

    [Fact]
    public void ReadNames_TableOffsetAndLengthOverflowInt_ReturnsEmpty()
    {
        byte[] font = FontFixtures.Ttf((3, 1, "Made Up Sans"));
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(20), 0x7FFFFFF0);
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(24), 0x7FFFFFF0);

        FontNameReader.ReadNames(font).Should().BeEmpty();
    }

    [Fact]
    public void ReadNames_HugeRecordCountInSmallTable_ReturnsWhatFits()
    {
        byte[] font = FontFixtures.Ttf((3, 1, "Made Up Sans"));
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(28 + 2), 0xFFFF);

        FontNameReader.ReadNames(font).Should().Equal("made up sans");
    }

    [Fact]
    public void ReadNames_CollectionClaimingHugeFaceCount_IsBoundedByTheBuffer()
    {
        byte[] collection = FontFixtures.Collection(FontFixtures.Ttf((3, 1, "Face One")));
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(8), 0xFFFFFFFF);

        FontNameReader.ReadNames(collection).Should().Contain("face one");
    }

    [Fact]
    public void ReadNames_CollectionFaceOffsetPointsAtTheCollectionHeader_ReturnsEmpty()
    {
        byte[] collection = FontFixtures.Collection(FontFixtures.Ttf((3, 1, "Face One")));
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(12), 0);

        FontNameReader.ReadNames(collection).Should().BeEmpty();
    }

    [Fact]
    public void ReadNames_WoffNameTableClaimingHugeOriginalLength_ReturnsEmpty()
    {
        byte[] woff = new byte[44 + 20 + 8];
        BinaryPrimitives.WriteUInt32BigEndian(woff, 0x774F4646);
        BinaryPrimitives.WriteUInt16BigEndian(woff.AsSpan(12), 1);
        Encoding.ASCII.GetBytes("name").CopyTo(woff, 44);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(48), 64);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(52), 8);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(56), 0x7FFFFFF0);

        FontNameReader.ReadNames(woff).Should().BeEmpty();
    }

    [Fact]
    public void ReadNames_WoffWithCompressedNameTable_ReturnsFamily()
    {
        string family = new('W', 300);
        byte[] table = FontFixtures.NameTable((3, 1, family));
        using MemoryStream packed = new();
        using (ZLibStream zlib = new(packed, CompressionLevel.SmallestSize, true))
            zlib.Write(table);
        byte[] compressed = packed.ToArray();
        byte[] woff = new byte[64 + compressed.Length];
        BinaryPrimitives.WriteUInt32BigEndian(woff, 0x774F4646);
        BinaryPrimitives.WriteUInt16BigEndian(woff.AsSpan(12), 1);
        Encoding.ASCII.GetBytes("name").CopyTo(woff, 44);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(48), 64);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(52), (uint)compressed.Length);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(56), (uint)table.Length);
        compressed.CopyTo(woff, 64);

        FontNameReader.ReadNames(woff).Should().Equal(family.ToLowerInvariant());
    }
}
