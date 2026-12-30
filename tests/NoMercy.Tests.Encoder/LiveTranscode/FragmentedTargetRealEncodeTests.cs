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

using System.Diagnostics;
using System.Globalization;
using Newtonsoft.Json.Linq;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Encoder.Integration;
using Xunit.Abstractions;

namespace NoMercy.Tests.Encoder.LiveTranscode;

/// <summary>The real ffmpeg makes a target from the start and again after a seek to 6 seconds.</summary>
[Trait("Category", "Integration")]
public sealed class FragmentedTargetRealEncodeTests(ITestOutputHelper output) : IDisposable
{
    private const int SampleRate = 48000;

    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan SeekPosition = TimeSpan.FromSeconds(6);

    private readonly string _folder = Directory.CreateTempSubdirectory("live-fragments-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [SkippableTheory]
    [InlineData(VideoCodecType.H264, "libx264", "sdr", "h264", "yuv420p", "bt709")]
    [InlineData(VideoCodecType.H265, "libx265", "hdr10", "hevc", "yuv420p10le", "smpte2084")]
    [InlineData(VideoCodecType.Av1, "libsvtav1", "hdr10", "av1", "yuv420p10le", "smpte2084")]
    public async Task PieceAfterASeek_PlaysWithTheInitPieceOfTheFirstRun(
        VideoCodecType codec,
        string encoder,
        string range,
        string madeCodec,
        string pixelFormat,
        string transfer
    )
    {
        string? ffmpeg = NoMercyFfmpegProbe.ResolveFfmpegPath();
        string? ffprobe = NoMercyFfmpegProbe.ResolveFfprobePath(ffmpeg);
        Skip.If(ffmpeg is null || ffprobe is null, "nomercy-ffmpeg is not installed");
        string film = await MakeHdrFilmAsync(ffmpeg);
        OfferTarget target = FragmentedTargetTests.MakeTarget(codec, encoder, range);
        LiveRunInput start = FragmentedTargetTests.MakeInput(
            target,
            FragmentedTargetTests.HdrFilm with
            {
                FilePath = film,
            }
        );

        string fromStart = await RunAsync(ffmpeg, start, "start");
        string afterSeek = await RunAsync(
            ffmpeg,
            start with
            {
                StartPosition = SeekPosition,
            },
            "seek"
        );

        byte[] initPiece = await ReadInitPieceAsync(fromStart);
        (await ReadInitPieceAsync(afterSeek)).Should().Equal(initPiece);
        JToken picture = await ProbeAsync(ffprobe, initPiece, afterSeek);
        output.WriteLine($"{encoder}: {picture.ToString(Newtonsoft.Json.Formatting.None)}");
        picture.Value<string>("codec_name").Should().Be(madeCodec);
        picture.Value<string>("pix_fmt").Should().Be(pixelFormat);
        picture.Value<string>("color_transfer").Should().Be(transfer);
        ReadStart(picture).Should().BeApproximately(SeekPosition.TotalSeconds, 0.1);
    }

    private static double ReadStart(JToken stream) =>
        double.Parse(stream.Value<string>("start_time") ?? "", CultureInfo.InvariantCulture);

    private async Task<JToken> MakeAndProbeAsync(
        string ffmpeg,
        string ffprobe,
        LiveRunInput input,
        string name
    )
    {
        string folder = await RunAsync(ffmpeg, input, name);
        return await ProbeAsync(ffprobe, await ReadInitPieceAsync(folder), folder);
    }

    [SkippableTheory]
    [InlineData("aac", "aac", 1024)]
    [InlineData("ac3", "ac3", 1536)]
    [InlineData("eac3", "eac3", 1536)]
    [InlineData("libmp3lame", "aac", 1024)]
    public async Task OwnSoundOfTheFilm_StartsWithThePictureAfterASeek(
        string filmEncoder,
        string madeCodec,
        double samplesPerFrame
    )
    {
        string? ffmpeg = NoMercyFfmpegProbe.ResolveFfmpegPath();
        string? ffprobe = NoMercyFfmpegProbe.ResolveFfprobePath(ffmpeg);
        Skip.If(ffmpeg is null || ffprobe is null, "nomercy-ffmpeg is not installed");
        string film = await MakeFilmWithSoundPlaylistAsync(ffmpeg, filmEncoder);
        string filmCodec = filmEncoder == "libmp3lame" ? "mp3" : filmEncoder;
        LiveRunInput picture = FragmentedTargetTests.MakeInput(
            FragmentedTargetTests.MakeTarget(VideoCodecType.H264, "libx264", "sdr") with
            {
                SoundAction = OfferTarget.Copy,
            },
            FragmentedTargetTests.WithSound(FragmentedTargetTests.PlainFilm, filmCodec) with
            {
                FilePath = film,
            }
        ) with
        {
            StartPosition = SeekPosition,
            VideoOnly = true,
        };
        LiveRunInput sound = picture with { VideoOnly = false, AudioRenditionOnly = true };

        JToken madePicture = await MakeAndProbeAsync(ffmpeg, ffprobe, picture, "picture");
        JToken madeSound = await MakeAndProbeAsync(ffmpeg, ffprobe, sound, "sound");

        double pictureStart = ReadStart(madePicture);
        double soundStart = ReadStart(madeSound);
        output.WriteLine($"{filmCodec} in .ts: picture {pictureStart}, sound {soundStart}");
        madeSound.Value<string>("codec_name").Should().Be(madeCodec);
        pictureStart.Should().BeApproximately(SeekPosition.TotalSeconds, 0.1);
        soundStart.Should().BeApproximately(pictureStart, samplesPerFrame / SampleRate);
    }

    [SkippableTheory]
    [InlineData(VideoCodecType.H264, "libx264", "sdr", 1920, 1080, 8000)]
    [InlineData(VideoCodecType.H265, "libx265", "hdr10", 1920, 1080, 8000)]
    [InlineData(VideoCodecType.Av1, "libsvtav1", "hdr10", 1920, 1080, 8000)]
    [InlineData(VideoCodecType.H264, "libx264", "sdr", 3840, 2160, 20000)]
    [InlineData(VideoCodecType.H265, "libx265", "hdr10", 3840, 2160, 20000)]
    [InlineData(VideoCodecType.Av1, "libsvtav1", "hdr10", 3840, 2160, 20000)]
    public async Task CodecsInTheMaster_PromiseAtLeastWhatTheEncoderMakes(
        VideoCodecType codec,
        string encoder,
        string range,
        int width,
        int height,
        int bitrateKbps
    )
    {
        string? ffmpeg = NoMercyFfmpegProbe.ResolveFfmpegPath();
        Skip.If(ffmpeg is null, "nomercy-ffmpeg is not installed");
        string film = await MakeHdrFilmAsync(ffmpeg);
        OfferTarget small = FragmentedTargetTests.MakeTarget(codec, encoder, range);
        OfferTarget target = small with
        {
            Quality = small.Quality with
            {
                Width = width,
                Height = height,
                BitrateKbps = bitrateKbps,
            },
        };
        LiveRunInput input = FragmentedTargetTests.MakeInput(
            target,
            FragmentedTargetTests.HdrFilm with
            {
                FilePath = film,
            }
        ) with
        {
            StopPosition = TimeSpan.FromSeconds(1),
        };

        string folder = await RunAsync(ffmpeg, input, "level");

        string promised = LivePictureFormat.Of(target).CodecsOf(target, target.Quality) ?? "";
        string made = InitPieceCodecs.Read(await ReadInitPieceAsync(folder));
        output.WriteLine($"{encoder} {height}p: promised {promised}, made {made}");
        (string promisedTier, int promisedLevel) = InitPieceCodecs.ReadTierAndLevel(promised);
        (string madeTier, int madeLevel) = InitPieceCodecs.ReadTierAndLevel(made);
        promisedTier.Should().Be(madeTier);
        promisedLevel.Should().BeGreaterThanOrEqualTo(madeLevel);
    }

    /// <summary>A film as the encoder of the server writes it: picture and sound in .ts playlists of their own.</summary>
    private async Task<string> MakeFilmWithSoundPlaylistAsync(string ffmpeg, string soundEncoder)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_folder, "film")).FullName;
        await ReadOutputAsync(
            ffmpeg,
            folder,
            [
                .. "-hide_banner -loglevel error -f lavfi".Split(' '),
                .. "-i testsrc2=duration=14:size=640x360:rate=24 -f lavfi".Split(' '),
                .. $"-i sine=frequency=440:sample_rate={SampleRate}:duration=14".Split(' '),
                .. "-map 0:v -map 1:a -c:v libx264 -preset ultrafast -pix_fmt yuv420p".Split(' '),
                .. $"-g 48 -c:a {soundEncoder} -ac 2 -f hls -hls_time 4".Split(' '),
                .. "-hls_playlist_type vod -master_pl_name master.m3u8".Split(' '),
                "-var_stream_map",
                "v:0,agroup:sound a:0,agroup:sound,language:eng",
                "-hls_segment_filename",
                "part_%v_%03d.ts",
                "list_%v.m3u8",
            ]
        );
        return Path.Combine(folder, "master.m3u8");
    }

    private async Task<string> MakeHdrFilmAsync(string ffmpeg)
    {
        string film = Path.Combine(_folder, "film.mkv");
        await ReadOutputAsync(
            ffmpeg,
            _folder,
            [
                .. "-hide_banner -loglevel error -f lavfi".Split(' '),
                .. "-i testsrc2=duration=14:size=640x360:rate=24".Split(' '),
                "-vf",
                "format=yuv420p10le,setparams=color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc",
                .. "-c:v libx265 -preset ultrafast".Split(' '),
                .. "-x265-params log-level=error:hdr10=1".Split(' '),
                film,
            ]
        );
        return film;
    }

    private async Task<string> RunAsync(string ffmpeg, LiveRunInput input, string name)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_folder, name)).FullName;
        await ReadOutputAsync(
            ffmpeg,
            folder,
            LiveFfmpegArgumentBuilder.Build(input with { OutputDirectory = folder })
        );
        return folder;
    }

    private static Task<byte[]> ReadInitPieceAsync(string folder) =>
        File.ReadAllBytesAsync(Directory.GetFiles(folder, "init*.mp4").Single());

    private async Task<JToken> ProbeAsync(string ffprobe, byte[] initPiece, string folder)
    {
        byte[] piece = await File.ReadAllBytesAsync(Path.Combine(folder, "seg_00001.m4s"));
        string joined = Path.Combine(_folder, "joined.mp4");
        await File.WriteAllBytesAsync(joined, [.. initPiece, .. piece]);
        string answer = await ReadOutputAsync(
            ffprobe,
            _folder,
            [.. "-v error -show_streams -of json".Split(' '), joined]
        );
        return JObject.Parse(answer)["streams"]!.Single();
    }

    private static async Task<string> ReadOutputAsync(
        string program,
        string folder,
        string[] arguments
    )
    {
        using CancellationTokenSource timeLimit = new(Deadline);
        using Process process = Process.Start(
            new ProcessStartInfo(program, arguments)
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            }
        )!;
        Task<string> text = process.StandardOutput.ReadToEndAsync(timeLimit.Token);
        string errors = await process.StandardError.ReadToEndAsync(timeLimit.Token);
        await process.WaitForExitAsync(timeLimit.Token);
        process.ExitCode.Should().Be(0, errors);
        return await text;
    }
}
