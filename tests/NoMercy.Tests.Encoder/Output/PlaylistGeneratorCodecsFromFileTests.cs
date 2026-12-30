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

using NoMercy.Encoder.BuildingBlocks;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Output;
using NoMercy.Encoder.Pipeline;
using NoMercy.Storage;
using NoMercy.Tests.Common.MadeFile;
using NoMercy.Tests.Encoder.Storage;

namespace NoMercy.Tests.Encoder.Output;

// CODECS stands only where the server always wrote it: released players drop what they cannot
// play by name. Its values come from the made files, not from the plan.
public class PlaylistGeneratorCodecsFromFileTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nomercy-master-{Guid.NewGuid():N}"
    );

    private readonly IStorage _storage = TestStorageFactory.CreateLocal();

    public void Dispose() => Directory.Delete(_root, true);

    private static VideoOutputPlan Video(string encoder) =>
        new(1920, 800, encoder, 23, 8000, "medium", "high", "4.0", false, "yuv420p", "[v0]", new());

    private static AudioOutputPlan Sound(string language, string codec, StreamAction action) =>
        new(codec, 192, 2, 48000, action, language, "0:a:0");

    private static AudioOutputPlan Copied(string language, string sourceCodec) =>
        new(
            "copy",
            0,
            6,
            48000,
            StreamAction.Copy,
            language,
            "0:a:0",
            SourceCodecName: sourceCodec
        );

    private VariantMetrics Made(string playlistKey, byte[] initPiece) =>
        new HlsVariantAnalyzer(_storage).Measure(
            MadeRendition.Write(_root, playlistKey, initPiece)
        );

    private string VersionLine(
        VideoOutputPlan video,
        byte[] picture,
        params (AudioOutputPlan Plan, byte[] Piece)[] tracks
    )
    {
        OutputPlan plan = new(
            Format: OutputFormat.Hls,
            VideoOutputs: [video],
            AudioOutputs: [.. tracks.Select(track => track.Plan)],
            SubtitleOutputs: [],
            Thumbnails: null
        );
        string master = new PlaylistGenerator().GenerateMasterPlaylist(
            plan,
            "Test.Title",
            new()
            {
                [PlaylistGenerator.VideoVariantKey(video)] = Made(
                    PlaylistGenerator.VideoVariantKey(video),
                    picture
                ),
            },
            tracks.ToDictionary(
                track => PlaylistGenerator.AudioVariantKey(track.Plan),
                track => Made(PlaylistGenerator.AudioVariantKey(track.Plan), track.Piece)
            )
        );

        // One line per sound group; the last group is the one a test is about.
        return master
            .Split('\n')
            .Last(line => line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.Ordinal));
    }

    [Fact]
    public void GenerateMasterPlaylist_CopiedPicture_WritesNoCodecs()
    {
        string line = VersionLine(
            Video("copy"),
            MadePieces.HevcMain10HighTier,
            (Sound("eng", "aac", StreamAction.Transcode), MadePieces.AacLowComplexity)
        );

        line.Should().NotContain("CODECS=");
    }

    [Fact]
    public void GenerateMasterPlaylist_CopiedDolbyAsTheOnlySound_NamesThePictureAlone()
    {
        string line = VersionLine(
            Video("libx264"),
            MadePieces.H264High31,
            (Copied("eng", "eac3"), MadePieces.Eac3)
        );

        line.Should().Contain(",CODECS=\"avc1.64001F\",");
    }

    [Fact]
    public void GenerateMasterPlaylist_CopiedDolbyBesideEncodedSound_NamesTheCopy()
    {
        string line = VersionLine(
            Video("libx264"),
            MadePieces.H264High31,
            (Sound("eng", "aac", StreamAction.Transcode), MadePieces.AacLowComplexity),
            (Copied("eng", "eac3"), MadePieces.Eac3)
        );

        line.Should().Contain(",CODECS=\"avc1.64001F,ec-3\",");
    }

    [Fact]
    public void GenerateMasterPlaylist_FileThatDiffersFromThePlan_NamesTheFile()
    {
        string line = VersionLine(
            Video("libx264"),
            MadePieces.H264High31,
            (Sound("eng", "aac", StreamAction.Transcode), MadePieces.AacHighEfficiency)
        );

        line.Should().Contain(",CODECS=\"avc1.64001F,mp4a.40.5\",");
    }

    [Fact]
    public void GenerateMasterPlaylist_TracksOfOneGroupWithDifferentProfiles_NamesEach()
    {
        string line = VersionLine(
            Video("libx264"),
            MadePieces.H264High31,
            (Sound("eng", "aac", StreamAction.Transcode), MadePieces.AacLowComplexity),
            (Sound("jpn", "aac", StreamAction.Transcode), MadePieces.AacHighEfficiency)
        );

        line.Should().Contain(",CODECS=\"avc1.64001F,mp4a.40.2,mp4a.40.5\",");
    }

    [Fact]
    public void GenerateMasterPlaylist_PictureFileThatNamesNoCodec_LeavesCodecsAway()
    {
        string line = VersionLine(
            Video("libx264"),
            new byte[512],
            (Sound("eng", "aac", StreamAction.Transcode), MadePieces.AacLowComplexity)
        );

        line.Should().NotContain("CODECS=");
    }

    [Fact]
    public void GenerateMasterPlaylist_SoundFileThatNamesNoCodec_LeavesCodecsAway()
    {
        string line = VersionLine(
            Video("libx264"),
            MadePieces.H264High31,
            (Sound("eng", "aac", StreamAction.Transcode), new byte[512])
        );

        line.Should().NotContain("CODECS=");
    }
}
