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

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Streaming.Dtos;
using NoMercy.Api.Services.LiveTranscode;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Common.Contracts.Handshake;
using Xunit;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>A session of a target in fMP4: the player gets one init piece and pieces it can join with it.</summary>
[Trait("Category", "Streaming")]
public sealed partial class FragmentedTargetTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private const string TargetId = "t:H265:1080p:hdr10";

    private static readonly LiveSessionChoiceDto Choice = new("offer", TargetId);

    [Fact]
    public async Task Playlists_NameTheInitPieceAndWhatIsReallyMade()
    {
        using LiveStartHost host = MakeHost();
        string session = await StartAsync(host);

        string master = await host.Viewer.GetStringAsync($"{session}/master.m3u8");
        string playlist = await host.Viewer.GetStringAsync($"{session}/playlist.m3u8");

        master
            .Should()
            .Contain(
                "VIDEO-RANGE=PQ,CODECS=\"hvc1.2.4.L120.B0,mp4a.40.2\",FRAME-RATE=23.976,AUDIO=\"audio\""
            );
        playlist.Should().StartWith("#EXTM3U").And.Contain("#EXT-X-VERSION:7");
        playlist.Should().Contain($"#EXT-X-MAP:URI=\"{session}/segment/0/init.mp4\"");
        playlist.Should().Contain($"{session}/segment/0/0.m4s").And.NotContain(".ts");
        string sound = host.Sessions.ActiveSessionIds.First(id => !session.EndsWith(id));
        string soundPlaylist = await host.Viewer.GetStringAsync(
            $"{LiveStartHost.SessionsUrl}/{sound}/playlist.m3u8"
        );
        soundPlaylist.Should().Contain("#EXT-X-MAP").And.NotContain(".ts");
    }

    [Fact]
    public async Task InitPiece_IsGivenOnlyWhenTheRunThatWritesItMadeAPiece()
    {
        using LiveStartHost host = MakeHost();
        string session = await StartAsync(host);
        string folder = FindFolder(host, session);
        await File.WriteAllTextAsync(Path.Combine(folder, "init_00000.mp4"), "half");
        Task<HttpResponseMessage> asked = host.Viewer.GetAsync($"{session}/segment/0/init.mp4");

        await File.WriteAllTextAsync(Path.Combine(folder, "init_00001.mp4"), "whole");
        await File.WriteAllTextAsync(Path.Combine(folder, "seg_00001.m4s"), "piece");

        await ExpectAsync(await asked, "whole");
        await ExpectAsync(await host.Viewer.GetAsync($"{session}/segment/0/1.m4s"), "piece");
    }

    [Fact]
    public async Task InitPiece_IsGivenToTheOwnerAndToNobodyElse()
    {
        using LiveStartHost host = MakeHost();
        string session = await StartAsync(host);
        string folder = FindFolder(host, session);
        await File.WriteAllTextAsync(Path.Combine(folder, "init_00000.mp4"), "whole");
        await File.WriteAllTextAsync(Path.Combine(folder, "seg_00000.m4s"), "piece");
        string address = $"{session}/segment/0/init.mp4";

        await ExpectAsync(await host.Viewer.GetAsync(address), "whole");
        HttpResponseMessage refused = await host.OtherUser.GetAsync(address);

        refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task InitPiece_OfASessionInTransportStream_IsNotFound()
    {
        OfferTarget plain = MakeTarget() with { Container = "hls_ts" };
        using LiveStartHost host = MakeHost(plain);
        string session = await StartAsync(host);
        string folder = FindFolder(host, session);
        await File.WriteAllTextAsync(Path.Combine(folder, "seg_00000.ts"), "piece");

        HttpResponseMessage piece = await host.Viewer.GetAsync($"{session}/segment/0/0.ts");
        HttpResponseMessage initPiece = await host.Viewer.GetAsync($"{session}/segment/0/init.mp4");

        piece.Content.Headers.ContentType?.MediaType.Should().Be("video/mp2t");
        initPiece.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OwnSoundOfTheFilm_IsMadeInFragmentsAndNeverTakenFromItsPlaylists()
    {
        OfferTarget target = MakeTarget() with { SoundAction = OfferTarget.Copy };
        using LiveStartHost host = MakeHost(target);
        GiveSoundPlaylists(host);

        string session = await StartAsync(host);

        string master = await host.Viewer.GetStringAsync($"{session}/master.m3u8");
        MatchCollection sounds = SoundAddress().Matches(master);
        sounds.Select(sound => sound.Groups["language"].Value).Should().Equal("eng", "jpn");
        foreach (string address in sounds.Select(sound => sound.Groups["address"].Value))
        {
            address.Should().StartWith(LiveStartHost.SessionsUrl);
            string playlist = await host.Viewer.GetStringAsync(address);
            playlist.Should().Contain("#EXT-X-MAP").And.NotContain(".ts");
        }
    }

    [Fact]
    public async Task OwnSoundOfTheFilm_StaysTheFilmsOwnBesideATransportStream()
    {
        OfferTarget plain = MakeTarget() with
        {
            Container = "hls_ts",
            SoundAction = OfferTarget.Copy,
        };
        using LiveStartHost host = MakeHost(plain);
        GiveSoundPlaylists(host);

        string session = await StartAsync(host);

        string master = await host.Viewer.GetStringAsync($"{session}/master.m3u8");
        master.Should().Contain("/audio_eng_aac/audio_eng_aac.m3u8");
        host.Sessions.ActiveSessionIds.Should().ContainSingle();
    }

    [Fact]
    public async Task QualityChange_DropsTheInitPieceAndNamesANewOne()
    {
        using LiveStartHost host = MakeHost();
        string session = await StartAsync(host);
        string folder = FindFolder(host, session);
        await File.WriteAllTextAsync(Path.Combine(folder, "init_00000.mp4"), "old");
        await File.WriteAllTextAsync(Path.Combine(folder, "seg_00000.m4s"), "old");

        HttpResponseMessage changed = await host.Viewer.PostAsync(
            $"{session}/quality",
            new StringContent("""{"quality_id":"720p"}""", encoding: null, "application/json")
        );

        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        Directory.GetFiles(folder).Should().BeEmpty();
        string playlist = await host.Viewer.GetStringAsync($"{session}/playlist.m3u8");
        playlist.Should().Contain($"{session}/segment/1/init.mp4");
    }

    [GeneratedRegex(
        "#EXT-X-MEDIA:TYPE=AUDIO.*LANGUAGE=\"(?<language>[^\"]+)\".*URI=\"(?<address>[^\"]+)\"",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SoundAddress();

    /// <summary>Gives the film the sound playlists that the encoder of the server writes beside a picture.</summary>
    private static void GiveSoundPlaylists(LiveStartHost host)
    {
        using MediaContext context = new();
        Ulid fileId = Ulid.Parse(host.FileId);
        VideoFile film = context.VideoFiles.Single(file => file.Id == fileId);
        Metadata metadata = context.Metadata.Single(row => row.Id == film.MetadataId);
        string[] languages = ["eng", "jpn"];
        metadata._audio = JsonConvert.SerializeObject(
            languages.Select(language => new StoredAudio
            {
                Language = language,
                FileName = $"/audio_{language}_aac/audio_{language}_aac.m3u8",
            })
        );
        context.SaveChanges();
    }

    private static async Task ExpectAsync(HttpResponseMessage response, string text)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("video/mp4");
        (await response.Content.ReadAsStringAsync()).Should().Be(text);
    }

    private static string FindFolder(LiveStartHost host, string session)
    {
        string sessionId = session[(session.LastIndexOf('/') + 1)..];
        host.Sessions.TryGetRuntime(sessionId, out LiveRuntimeSession runtime).Should().BeTrue();
        return Directory.CreateDirectory(runtime.ScratchDirectory ?? "").FullName;
    }

    /// <returns>The address of the session.</returns>
    private static async Task<string> StartAsync(LiveStartHost host)
    {
        JObject answer = await host.StartChoiceAsync(JObject.FromObject(Choice));
        return $"{LiveStartHost.SessionsUrl}/{answer["session_id"]}";
    }

    /// <param name="target">The target the player chooses; HEVC in HDR10 when the test does not care.</param>
    private LiveStartHost MakeHost(OfferTarget? target = null)
    {
        PlaybackOffer offer = JsonConvert.DeserializeObject<PlaybackOffer>(
            $"{HandshakeContract.Cases["offers"]?["hdr_only"]}"
        )!;
        Mock<ILiveTargetFinder> finder = new();
        finder
            .Setup(targets =>
                targets.FindAsync(
                    It.IsAny<Ulid>(),
                    It.IsAny<LiveSessionChoiceDto>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new LiveTargetAnswer(offer, target ?? MakeTarget()));
        return new(
            factory,
            LiveStartHost.MakeSource("hevc", 10, "smpte2084"),
            services => services.AddSingleton(finder.Object)
        );
    }

    private static OfferTarget MakeTarget() =>
        new()
        {
            Id = TargetId,
            Container = "hls_fmp4",
            VideoAction = OfferTarget.Encode,
            SoundAction = OfferTarget.Encode,
            Video = new()
            {
                Codec = "H265",
                Width = 1920,
                Height = 1080,
                FrameRate = 23.976,
                BitDepth = 10,
                Range = "hdr10",
            },
            Sound = [],
            Quality = new(
                Id: "1080p",
                Label: "1080p",
                Width: 1920,
                Height: 1080,
                Codec: VideoCodecType.H265,
                BitrateKbps: 8000,
                Encoder: "libx265",
                IsHardwareAccelerated: false,
                ExpectedSpeed: 2,
                CanRealtime: true
            ),
        };
}
