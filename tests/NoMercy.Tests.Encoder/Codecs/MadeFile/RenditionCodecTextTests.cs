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

using NoMercy.Encoder.Codecs.MadeFile;
using NoMercy.Storage;
using NoMercy.Tests.Common.MadeFile;
using NoMercy.Tests.Encoder.Storage;

namespace NoMercy.Tests.Encoder.Codecs.MadeFile;

public class RenditionCodecTextTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"nomercy-made-{Guid.NewGuid():N}"
    );

    private readonly IStorage _storage = TestStorageFactory.CreateLocal();

    public RenditionCodecTextTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, true);

    private string? ReadInitPiece(byte[] initPiece)
    {
        File.WriteAllBytes(Path.Combine(_directory, "init.mp4"), initPiece);
        return RenditionCodecText.Read(
            _storage,
            _directory,
            ["#EXTM3U", "#EXT-X-MAP:URI=\"init.mp4\"", "#EXTINF:6.0,", "piece.m4s"]
        );
    }

    private string? ReadTransportStream(byte[] piece)
    {
        File.WriteAllBytes(Path.Combine(_directory, "piece.ts"), piece);
        return RenditionCodecText.Read(
            _storage,
            _directory,
            ["#EXTM3U", "#EXTINF:6.0,", "piece.ts"]
        );
    }

    [Theory]
    [InlineData(nameof(MadePieces.H264High31), "avc1.64001F")]
    [InlineData(nameof(MadePieces.HevcMain10HighTier), "hvc1.2.4.H150.90")]
    [InlineData(nameof(MadePieces.Av1TenBit), "av01.0.08M.10")]
    [InlineData(nameof(MadePieces.AacLowComplexity), "mp4a.40.2")]
    [InlineData(nameof(MadePieces.AacHighEfficiency), "mp4a.40.5")]
    [InlineData(nameof(MadePieces.Eac3), "ec-3")]
    [InlineData(nameof(MadePieces.Ac3), "ac-3")]
    public void Read_InitPiece_NamesTheCodecOfItsTrack(string piece, string expected)
    {
        byte[] initPiece = (byte[])typeof(MadePieces).GetProperty(piece)!.GetValue(null)!;

        ReadInitPiece(initPiece).Should().Be(expected);
    }

    [Fact]
    public void Read_H264TransportStream_TakesProfileAndLevelFromTheSequenceSet()
    {
        byte[] piece = MadePieces.TransportStream(0x1B, 0, 0, 0, 1, 0x67, 0x4D, 0x40, 0x1E, 0x80);

        ReadTransportStream(piece).Should().Be("avc1.4D401E");
    }

    [Fact]
    public void Read_HevcTransportStream_DropsTheEscapeBytesOfTheSequenceSet()
    {
        byte[] piece = MadePieces.TransportStream(
            0x24,
            [0, 0, 1, 0x42, 0x01, 0x01, 0x01, 0x60, 0, 0, 3, 0, 0x90, 0, 0, 3, 0, 0, 3, 0, 93]
        );

        ReadTransportStream(piece).Should().Be("hvc1.1.6.L93.90");
    }

    [Theory]
    [InlineData(0x0F, new byte[] { 0xFF, 0xF1, 0x4C, 0x80 }, "mp4a.40.2")]
    [InlineData(0x81, new byte[] { 0x0B, 0x77 }, "ac-3")]
    [InlineData(0x87, new byte[] { 0x0B, 0x77 }, "ec-3")]
    public void Read_SoundTransportStream_NamesTheCodecOfItsTrack(
        int streamType,
        byte[] stream,
        string expected
    )
    {
        ReadTransportStream(MadePieces.TransportStream(streamType, stream)).Should().Be(expected);
    }

    [Fact]
    public void Read_PieceThatNamesNoCodec_GivesNothing()
    {
        ReadInitPiece(new byte[512]).Should().BeNull();
        ReadTransportStream(new byte[512]).Should().BeNull();
    }
}
