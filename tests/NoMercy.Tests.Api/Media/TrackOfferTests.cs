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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Storage;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Common.Contracts.Handshake;
using Xunit;

namespace NoMercy.Tests.Api.Media;

[Trait("Category", "Media")]
public sealed class TrackOfferTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private const string FlacWithCover = """
        {"streams": [
            {"codec_type": "audio", "codec_name": "flac", "channels": 2, "sample_rate": "44100",
             "bits_per_raw_sample": "16"},
            {"codec_type": "video", "codec_name": "mjpeg", "width": 600, "height": 600,
             "disposition": {"attached_pic": 1}}
        ],
         "format": {"format_name": "flac", "duration": "200.0", "bit_rate": "900000"}}
        """;

    // A measured machine: without it no offer of a picture can say anything about targets.
    private static readonly SpeedIndex Speeds = new(
        new() { [new(VideoCodecType.H264, "libx264", 1920, null)] = new(120, 5, default) }
    );

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nm-track-offer-{Guid.NewGuid():N}"
    );
    private readonly Ulid _folderId = Ulid.NewUlid();
    private readonly Guid _trackId = Guid.NewGuid();
    private readonly Mock<IMediaAnalyzer> _analyzer = new();
    private readonly WebApplicationFactory<Service.Startup> _host;
    private readonly HttpClient _viewer;

    public TrackOfferTests(NoMercyApiFactory factory)
    {
        _analyzer
            .Setup(analyzer =>
                analyzer.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new MediaInfo(
                    "/synthetic/track.flac",
                    "flac",
                    TimeSpan.FromSeconds(200),
                    900,
                    0,
                    [],
                    [],
                    [],
                    [],
                    Ffprobe: JObject.Parse(FlacWithCover)
                )
            );
        _host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(_analyzer.Object);
                services.AddSingleton(
                    Mock.Of<ISpeedIndexProvider>(provider => provider.Current == Speeds)
                );
                services.AddSingleton(
                    new PlaybackFactsSchedule
                    {
                        StartDelay = TimeSpan.FromHours(1),
                        AskedFileTimeout = TimeSpan.FromSeconds(1),
                    }
                );
            })
        );
        _viewer = _host.CreateClient().AsAuthenticated();
        AddTrack();
    }

    public void Dispose()
    {
        using MediaContext context = new();
        context.LibraryTrack.Where(link => link.TrackId == _trackId).ExecuteDelete();
        context.Tracks.Where(track => track.Id == _trackId).ExecuteDelete();
        context.Metadata.Where(row => row.HostFolder == HostFolder).ExecuteDelete();
        context.Folders.Where(folder => folder.Id == _folderId).ExecuteDelete();
        _host.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private string HostFolder => _root.Replace('\\', '/');

    private string OfferUrl => $"/api/v1/streaming/offers/track/{_trackId}";

    private void AddTrack()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "synthetic track.flac"), "synthetic");
        using MediaContext context = new();
        context.Folders.Add(
            new Folder
            {
                Id = _folderId,
                Path = _root,
                DriverId = Driver.SystemLocalDriverId,
            }
        );
        context.Tracks.Add(
            new Track
            {
                Id = _trackId,
                Name = "Synthetic Track",
                Duration = "03:20",
                Filename = "/synthetic track.flac",
                Folder = "/album",
                HostFolder = HostFolder,
                FolderId = _folderId,
                LibraryFolder = null!,
                Metadata = null!,
            }
        );
        context.SaveChanges();
        context.LibraryTrack.Add(
            new() { LibraryId = NoMercyApiFactory.MusicLibraryId, TrackId = _trackId }
        );
        context.SaveChanges();
    }

    private void StoreFacts(string container = "flac", VideoFacts? picture = null)
    {
        using MediaContext context = new();
        Metadata row = new()
        {
            Type = MediaType.Music,
            Filename = "/synthetic track.flac",
            HostFolder = HostFolder,
            _video = JsonConvert.SerializeObject(
                new List<StoredVideo>
                {
                    new()
                    {
                        IsSourceFile = true,
                        FileName = "/synthetic track.flac",
                        Container = container,
                        TotalKbps = 2900,
                        Facts = picture,
                    },
                }
            ),
            _audio = JsonConvert.SerializeObject(
                new List<StoredAudio>
                {
                    new()
                    {
                        IsSourceFile = true,
                        FileName = "/synthetic track.flac",
                        Facts = new()
                        {
                            Codec = "Flac",
                            Channels = 2,
                            SampleRateHz = 96000,
                            BitDepth = 24,
                        },
                    },
                }
            ),
        };
        context.Metadata.Add(row);
        context.SaveChanges();
        context
            .Tracks.Where(track => track.Id == _trackId)
            .ExecuteUpdate(update => update.SetProperty(track => track.MetadataId, row.Id));
    }

    private async Task<JObject> ReadOfferAsync()
    {
        HttpResponseMessage response = await _viewer.GetAsync(OfferUrl);
        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        HandshakeContract.FindOfferErrors(body).Should().BeEmpty();
        return JObject.Parse(body);
    }

    [Fact]
    public async Task TrackOffer_OfAProbedTrack_NamesItsSoundWithoutAProbe()
    {
        StoreFacts();

        JObject offer = await ReadOfferAsync();

        JToken version = offer["versions"]!.Should().ContainSingle().Subject;
        version.Value<string>("url").Should().Be($"/{_folderId}/album/synthetic%20track.flac");
        version.Value<string>("container").Should().Be("flac");
        version.Value<int>("bitrate_kbps").Should().Be(2900);
        version["video"].Should().BeNull();
        version["sound"]![0]!.Value<string>("codec").Should().Be("Flac");
        version["sound"]![0]!.Value<int>("sample_rate_hz").Should().Be(96000);
        version["sound"]![0]!.Value<int>("bit_depth").Should().Be(24);
        offer["targets"].Should().BeEmpty();
        _analyzer.Invocations.Should().BeEmpty();
    }

    [Theory]
    [InlineData("mp4")]
    [InlineData("mkv")]
    public async Task TrackOffer_OfATrackInAContainerWithAPicture_HasNoTarget(string container)
    {
        StoreFacts(
            container,
            new()
            {
                Codec = "H264",
                Width = 1920,
                Height = 1080,
                BitDepth = 8,
                Range = "sdr",
            }
        );

        JObject offer = await ReadOfferAsync();

        offer["versions"]!.Should().ContainSingle();
        offer["targets"].Should().BeEmpty();
    }

    [Fact]
    public async Task TrackOffer_OfATrackNotProbedYet_ProbesItNow()
    {
        JObject offer = await ReadOfferAsync();

        JToken sound = offer["versions"]![0]!["sound"]![0]!;
        sound.Value<string>("codec").Should().Be("Flac");
        sound.Value<int>("sample_rate_hz").Should().Be(44100);
        sound.Value<int>("channels").Should().Be(2);
    }

    [Fact]
    public async Task TrackOffer_WhenTheProbeTakesTooLong_IsNotFound()
    {
        _analyzer
            .Setup(analyzer =>
                analyzer.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(new TaskCompletionSource<MediaInfo>().Task);

        HttpResponseMessage response = await _viewer
            .GetAsync(OfferUrl)
            .WaitAsync(TimeSpan.FromSeconds(30));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        _analyzer.Invocations.Should().NotBeEmpty();
    }

    [Fact]
    public async Task TrackOffer_ForAUserWithoutTheLibrary_IsNotFound()
    {
        StoreFacts();

        HttpResponseMessage response = await _host
            .CreateClient()
            .AsSecondaryUser()
            .GetAsync(OfferUrl);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
