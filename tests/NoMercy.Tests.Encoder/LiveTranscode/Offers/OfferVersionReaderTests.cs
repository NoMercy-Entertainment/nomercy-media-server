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

using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

public sealed class OfferVersionReaderTests
{
    [Fact]
    public void Read_MasterThatNamesNoCodecs_KeepsTheStoredCodecTag()
    {
        // The second picture is not probed, so the offer still reads the master.
        OfferSource source = new()
        {
            FileId = "01JGFILE000000000000000001",
            Url = "/share/film/film.m3u8",
            TracksUrl = "/api/v1/streaming/offers/files/01JGFILE000000000000000001/tracks",
            MasterText = """
                #EXTM3U
                #EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x800
                copied/copied.m3u8
                #EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x268
                small/small.m3u8
                """,
            Videos =
            [
                new()
                {
                    FileName = "/copied/copied.m3u8",
                    Container = "hls_fmp4",
                    VariantUri = "copied/copied.m3u8",
                    CodecTag = "hvc1.2.4.L150.90",
                    Facts = new()
                    {
                        Codec = "H265",
                        Width = 1920,
                        Height = 800,
                    },
                },
                new() { FileName = "/small/small.m3u8" },
            ],
        };

        OfferVersion version = OfferVersionReader
            .Read(source)
            .Single(listed => listed.VariantUri == "copied/copied.m3u8");

        version.Video?.CodecTag.Should().Be("hvc1.2.4.L150.90");
    }
}
