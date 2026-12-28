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

using NoMercy.Encoder.Output;
using NoMercy.Storage;
using NoMercy.Tests.Common.MadeFile;
using NoMercy.Tests.Encoder.Storage;

namespace NoMercy.Tests.Encoder.Output;

public class HlsMasterVersionRepairTests : IDisposable
{
    private const string VersionLine =
        "#EXT-X-STREAM-INF:BANDWIDTH=100,AVERAGE-BANDWIDTH=90,RESOLUTION=1920x800,CODECS=\"avc1.640028,mp4a.40.2\",AUDIO=\"audio_aac\"";

    private static readonly string Master = string.Join(
        '\n',
        "#EXTM3U",
        "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_aac\",URI=\"audio_eng/audio_eng.m3u8\"",
        "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_aac\",URI=\"audio_jpn/audio_jpn.m3u8\"",
        VersionLine,
        "video_SDR/video_SDR.m3u8",
        ""
    );

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nomercy-repair-{Guid.NewGuid():N}"
    );

    private readonly IStorage _storage = TestStorageFactory.CreateLocal();

    public void Dispose() => Directory.Delete(_root, true);

    private string Repair(byte[] picture, string? master = null)
    {
        MadeRendition.Write(_root, "video_SDR/video_SDR", picture, 600_000);
        MadeRendition.Write(_root, "audio_eng/audio_eng", MadePieces.AacLowComplexity, 6_000);
        MadeRendition.Write(_root, "audio_jpn/audio_jpn", MadePieces.AacHighEfficiency, 60_000);

        return new HlsMasterVersionRepair(_storage).Repair(_root, master ?? Master);
    }

    [Fact]
    public void Repair_VersionLineWithoutCodecs_GetsNone()
    {
        Repair(
                MadePieces.H264High31,
                Master.Replace(",CODECS=\"avc1.640028,mp4a.40.2\"", string.Empty)
            )
            .Should()
            .NotContain("CODECS=");
    }

    [Fact]
    public void Repair_VersionLineThatNamesThePictureAlone_KeepsTheSoundUnnamed()
    {
        Repair(MadePieces.H264High31, Master.Replace(",mp4a.40.2\"", "\""))
            .Should()
            .Contain(",CODECS=\"avc1.64001F\",");
    }

    [Fact]
    public void Repair_VersionLine_TakesBandwidthAndCodecsFromTheFiles()
    {
        Repair(MadePieces.H264High31)
            .Should()
            .Contain(
                "#EXT-X-STREAM-INF:BANDWIDTH=880000,AVERAGE-BANDWIDTH=880000,RESOLUTION=1920x800,CODECS=\"avc1.64001F,mp4a.40.2,mp4a.40.5\",AUDIO=\"audio_aac\""
            );
    }

    [Fact]
    public void Repair_PictureFileThatNamesNoCodec_KeepsTheCodecsItHad()
    {
        Repair(new byte[512]).Should().Contain(",CODECS=\"avc1.640028,mp4a.40.2\",");
    }

    [Fact]
    public void Repair_VersionWithoutItsFiles_LeavesTheMasterAlone()
    {
        Directory.CreateDirectory(_root);

        new HlsMasterVersionRepair(_storage).Repair(_root, Master).Should().BeSameAs(Master);
    }
}
