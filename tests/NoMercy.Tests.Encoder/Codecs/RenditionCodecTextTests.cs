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

using Moq;
using NoMercy.Encoder.Codecs.MadeFile;
using NoMercy.Storage;
using NoMercy.Tests.Common.MadeFile;

namespace NoMercy.Tests.Encoder.Codecs;

public sealed class RenditionCodecTextTests
{
    [Fact]
    public void Read_ByteRangeRendition_ReadsOnlyTheStartOfItsOneFile()
    {
        // The init range of a single-file rendition names the whole, large file.
        Mock<IStorage> storage = new();
        storage.Setup(files => files.Exists("video.mp4")).Returns(true);
        storage
            .Setup(files => files.OpenRead("video.mp4"))
            .Returns(() => new MemoryStream(MadePieces.H264High31));
        storage.Setup(files => files.Read("video.mp4")).Throws<InvalidOperationException>();

        string? codec = RenditionCodecText.Read(
            storage.Object,
            string.Empty,
            ["#EXTM3U", "#EXT-X-MAP:URI=\"video.mp4\",BYTERANGE=\"1000@0\"", "video.mp4"]
        );

        codec.Should().Be("avc1.64001F");
    }
}
