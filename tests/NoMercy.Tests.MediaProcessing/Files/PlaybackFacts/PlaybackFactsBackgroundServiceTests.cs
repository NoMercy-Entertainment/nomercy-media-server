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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Startup;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.NmSystem.Monitoring;
using NoMercy.Tests.Common.MadeFile;

namespace NoMercy.Tests.MediaProcessing.Files.PlaybackFacts;

public sealed class PlaybackFactsBackgroundServiceTests : IDisposable
{
    private const string PictureName = "/video_1920x800/video_1920x800.m3u8";

    private const string PicturePiece = """
        {"streams": [{"codec_type": "video", "codec_name": "h264", "width": 1920, "height": 800,
            "pix_fmt": "yuv420p", "bit_rate": "7000000", "duration": "6.0"}],
         "format": {"format_name": "mov,mp4,m4a,3gp,3g2,mj2", "duration": "6.0"}}
        """;
    private const string SoundPiece = """
        {"streams": [{"codec_type": "audio", "codec_name": "aac", "profile": "LC", "channels": 2, "bit_rate": "128000"}],
         "format": {"format_name": "mpegts", "duration": "6.0"}}
        """;
    private const string Master = """
        #EXTM3U
        #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aac",LANGUAGE="eng",URI="audio_eng/audio_eng.m3u8"
        #EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x800,CODECS="avc1.640028,mp4a.40.2",AUDIO="aac"
        video_1920x800/video_1920x800.m3u8
        """;

    private readonly ProbeLibrary _library = new();
    private readonly BackgroundPause _pause = new();
    private readonly MediaActivityMonitor _playback = new();
    private readonly Mock<IEncoderActivityProbe> _encoder = new();

    public void Dispose() => _library.Dispose();

    /// <summary>Runs the service until its first round is over, or until it rests because the server is busy.</summary>
    private async Task RunOneRoundAsync()
    {
        Mock<IBackgroundPause> pause = new();
        TaskCompletionSource rests = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pause
            .Setup(server => server.WaitWhilePausedAsync(It.IsAny<CancellationToken>()))
            .Returns(
                (CancellationToken ct) =>
                {
                    if (_pause.IsPaused)
                        rests.TrySetResult();
                    return _pause.WaitWhilePausedAsync(ct);
                }
            );
        pause
            .Setup(server => server.DelayAsync(It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Returns(
                (TimeSpan _, CancellationToken ct) =>
                {
                    rests.TrySetResult();
                    return Task.Delay(Timeout.Infinite, ct);
                }
            );
        using PlaybackFactsBackgroundService service = new(
            _library.Store,
            _library.Probe,
            new() { StartDelay = TimeSpan.Zero },
            Mock.Of<IServerPhaseTracker>(tracker =>
                tracker.WhenReachedAsync(BootStage.Binaries, It.IsAny<CancellationToken>())
                == Task.CompletedTask
            ),
            pause.Object,
            _encoder.Object,
            _playback,
            NullLogger<PlaybackFactsBackgroundService>.Instance
        );

        await service.StartAsync(CancellationToken.None);
        await rests.Task.WaitAsync(TestDeadlines.SafetyNet);
        await service.StopAsync(CancellationToken.None);
    }

    private Ulid AddMovieFile(string folder)
    {
        _library.WriteFile($"{folder}/film.mkv", ProbeLibrary.MovieFile);
        return _library.AddRow(folder, "/film.mkv", videos: [], sounds: []);
    }

    private Ulid AddEncodedFilm()
    {
        _library.WriteFile("film/film.m3u8", Master);
        _library.WriteFile(
            "film/video_1920x800/video_1920x800.m3u8",
            "#EXTM3U\n#EXT-X-MAP:URI=\"init.mp4\"\n#EXTINF:6.0,\npiece%200.m4s\n#EXTINF:6.0,\npiece%201.m4s\n"
        );
        _library.WriteFile("film/video_1920x800/init.mp4", "");
        _library.WriteFile("film/video_1920x800/piece 0.m4s", PicturePiece);
        _library.WriteFile("film/audio_eng/audio_eng.m3u8", "#EXTM3U\n#EXTINF:6.0,\n0.ts\n");
        _library.WriteFile("film/audio_eng/0.ts", SoundPiece);
        return _library.AddRow(
            "film",
            "/film.m3u8",
            [new() { Width = 1920, FileName = PictureName }],
            [new() { Language = "eng", FileName = "/audio_eng/audio_eng.m3u8" }]
        );
    }

    [Fact]
    public async Task SingleFileFromAnOldScan_GetsItsFactsAndKeepsItsChangeTime()
    {
        Ulid movie = AddMovieFile("film");
        DateTime changedAt = _library.ReadRow(movie).UpdatedAt;

        await RunOneRoundAsync();

        Metadata row = _library.ReadRow(movie);
        StoredVideo file = row.StoredVideos.Should().ContainSingle().Subject;
        (file.IsSourceFile, file.Container, file.TotalKbps, file.FileName)
            .Should()
            .Be((true, "mkv", 9500, "/film.mkv"));
        (file.Facts?.Codec, file.Facts?.BitDepth, file.Facts?.Range)
            .Should()
            .Be(("H265", 10, "hdr10"));
        SoundFacts? sound = row.StoredAudios.Should().ContainSingle().Subject.Facts;
        (sound?.Codec, sound?.Version, sound?.Channels, sound?.Language)
            .Should()
            .Be(("Dts", "hd_ma", 6, "eng"));
        row.Video.Should().BeEmpty("clients do not get the entry of the file itself");
        row.UpdatedAt.Should().Be(changedAt);
    }

    private const string FlacWithCover = """
        {"streams": [
            {"codec_type": "audio", "codec_name": "flac", "channels": 2, "sample_rate": "44100",
             "bits_per_raw_sample": "16"},
            {"codec_type": "video", "codec_name": "mjpeg", "disposition": {"attached_pic": 1}}
        ],
         "format": {"format_name": "flac", "duration": "200.0", "bit_rate": "900000"}}
        """;

    [Fact]
    public async Task TrackFromAnOldScan_GetsItsSoundFacts()
    {
        Guid track = _library.AddTrack("album", "/song.flac", FlacWithCover);

        await RunOneRoundAsync();

        Metadata? row = _library.ReadTrackRow(track);
        row?.Type.Should().Be(MediaType.Music);
        StoredVideo? file = row?.StoredVideos.Should().ContainSingle().Subject;
        (file?.IsSourceFile, file?.Container, file?.TotalKbps, file?.Facts)
            .Should()
            .Be((true, "flac", 900, null));
        SoundFacts? sound = row?.StoredAudios.Should().ContainSingle().Subject.Facts;
        (sound?.Codec, sound?.Channels, sound?.SampleRateHz, sound?.BitDepth)
            .Should()
            .Be(("Flac", 2, 44100, 16));
    }

    [Fact]
    public async Task ProbedTrack_IsNotProbedAgain()
    {
        _library.AddTrack("album", "/song.flac", FlacWithCover);
        await RunOneRoundAsync();
        int readsOfOneProbe = _library.ProbedInputs.Count;

        await RunOneRoundAsync();

        readsOfOneProbe.Should().BePositive();
        _library.ProbedInputs.Should().HaveCount(readsOfOneProbe);
    }

    [Fact]
    public async Task Hdr10PlusOnTheFirstFrame_IsStoredAsTheRange()
    {
        Ulid movie = AddMovieFile("film-plus");

        await RunOneRoundAsync();

        _library.ReadRow(movie).StoredVideos.Single().Facts?.Range.Should().Be("hdr10plus");
    }

    [Fact]
    public async Task EncodedFilm_IsProbedByTheInitSectionJoinedWithItsFirstPiece()
    {
        Ulid film = AddEncodedFilm();

        await RunOneRoundAsync();

        Metadata row = _library.ReadRow(film);
        StoredVideo picture = row.StoredVideos.Should().ContainSingle().Subject;
        (picture.Container, picture.VariantUri, picture.CodecTag, picture.TotalKbps)
            .Should()
            .Be(("hls_fmp4", "video_1920x800/video_1920x800.m3u8", "avc1.640028", 5000));
        (picture.Facts?.Codec, picture.Facts?.BitrateKbps)
            .Should()
            .Be(("H264", null), "six seconds do not tell the bit rate of the film");
        SoundFacts? sound = row.StoredAudios.Should().ContainSingle().Subject.Facts;
        (sound?.Codec, sound?.Channels, sound?.BitrateKbps).Should().Be(("Aac", 2, null));
        _library
            .ProbedInputs.Should()
            .ContainSingle(input => input.StartsWith("concat:"))
            .Which.Should()
            .MatchRegex(@"^concat:.*init\.mp4\|.*piece 0\.m4s$");
    }

    [Fact]
    public async Task EncodedFilmWhoseMasterNamesNoCodecs_GetsTheCodecTagOfTheMadeFile()
    {
        Ulid film = AddEncodedFilm();
        _library.WriteFile(
            "film/film.m3u8",
            Master.Replace(",CODECS=\"avc1.640028,mp4a.40.2\"", string.Empty)
        );
        _library.WriteBytes("film/video_1920x800/init.mp4", MadePieces.H264High31);

        await RunOneRoundAsync();

        _library.ReadRow(film).StoredVideos.Single().CodecTag.Should().Be("avc1.64001F");
    }

    [Fact]
    public async Task PlaybackThatStarts_StopsTheRunningProbe()
    {
        Ulid movie = AddMovieFile("film");
        bool isStopped = false;
        _library.WhileProbing = async ct =>
        {
            _playback.Touch();
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                isStopped = true;
                throw;
            }
        };

        await RunOneRoundAsync();

        isStopped.Should().BeTrue();
        _library.ReadRow(movie).StoredVideos.Should().BeEmpty();
    }

    [Fact]
    public async Task UnreadableFile_DoesNotStopTheOthers()
    {
        _library.WriteFile("broken/film.mkv", "this is no answer of ffprobe");
        Ulid broken = _library.AddRow("broken", "/film.mkv", videos: [], sounds: []);
        Ulid movie = AddMovieFile("film");

        await RunOneRoundAsync();

        _library.ReadRow(broken).StoredVideos.Should().BeEmpty();
        _library.ReadRow(movie).StoredVideos.Should().ContainSingle();
    }

    [Fact]
    public async Task ProbedFile_IsNotProbedAgain()
    {
        AddMovieFile("film");
        await RunOneRoundAsync();

        await RunOneRoundAsync();

        _library.ProbedInputs.Should().ContainSingle();
    }

    [Theory]
    [InlineData("playback")]
    [InlineData("encode")]
    [InlineData("pause")]
    public async Task BusyOrPausedServer_ProbesNothing(string reason)
    {
        AddMovieFile("film");
        if (reason == "playback")
            _playback.Touch();
        if (reason == "pause")
            _pause.Pause();
        _encoder.Setup(encoder => encoder.IsBusy).Returns(reason == "encode");

        await RunOneRoundAsync();

        _library.ProbedInputs.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_RowChangedByAScanMeanwhile_KeepsTheRowOfTheScan()
    {
        Ulid movie = AddMovieFile("film");
        PlaybackFactsFile? file = await _library.Store.FindAsync(movie, CancellationToken.None);
        PlaybackFactsFile readBeforeTheScan = file! with { VideoColumn = "[]", AudioColumn = null };

        bool isSaved = await _library.Store.SaveAsync(
            readBeforeTheScan,
            new([new() { FileName = "/old.mkv" }], []),
            CancellationToken.None
        );

        isSaved.Should().BeFalse();
        _library.ReadRow(movie).StoredVideos.Should().BeEmpty();
    }
}
