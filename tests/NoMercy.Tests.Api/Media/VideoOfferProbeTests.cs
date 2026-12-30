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
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Storage;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Common.Contracts.Handshake;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>A plain mp4 whose facts were never read, asked for by a viewer.</summary>
[Trait("Category", "Media")]
public sealed class VideoOfferProbeTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private const int MovieId = 920001;

    private const string Mp4Facts = """
        {"streams": [
            {"codec_type": "video", "codec_name": "h264", "width": 1920, "height": 1080,
             "pix_fmt": "yuv420p", "r_frame_rate": "24/1", "avg_frame_rate": "24/1"},
            {"codec_type": "audio", "codec_name": "aac", "channels": 2, "sample_rate": "48000"}
        ],
         "format": {"format_name": "mov,mp4,m4a,3gp,3g2,mj2", "duration": "2520.0",
                    "bit_rate": "6000000"}}
        """;

    private static readonly SpeedIndex Measured = new(
        new() { [new(VideoCodecType.H264, "libx264", 1920, null)] = new(120, 5, default) }
    );

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nm-video-offer-{Guid.NewGuid():N}"
    );
    private readonly Ulid _folderId = Ulid.NewUlid();
    private readonly Ulid _fileId = Ulid.NewUlid();
    private readonly Mock<IMediaAnalyzer> _analyzer = new();
    private readonly WebApplicationFactory<Service.Startup> _host;
    private readonly HttpClient _viewer;

    public VideoOfferProbeTests(NoMercyApiFactory factory)
    {
        SetUpAnalyzer(Task.FromResult(MakeMediaInfo()));
        _host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(_analyzer.Object);
                services.AddSingleton(
                    Mock.Of<ISpeedIndexProvider>(provider => provider.Current == Measured)
                );
                services.AddSingleton(
                    new PlaybackFactsSchedule
                    {
                        StartDelay = TimeSpan.FromHours(1),
                        AskedFileTimeout = TimeSpan.FromSeconds(8),
                    }
                );
            })
        );
        _viewer = _host.CreateClient().AsAuthenticated();
        AddMovie();
    }

    public void Dispose()
    {
        using MediaContext context = new();
        context.VideoFiles.Where(file => file.Id == _fileId).ExecuteDelete();
        context.Metadata.Where(row => row.HostFolder == HostFolder).ExecuteDelete();
        context.LibraryMovie.Where(link => link.MovieId == MovieId).ExecuteDelete();
        context.Movies.Where(movie => movie.Id == MovieId).ExecuteDelete();
        context.Folders.Where(folder => folder.Id == _folderId).ExecuteDelete();
        _host.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private string HostFolder => $"{_root.Replace('\\', '/')}/Film";

    private string OfferUrl => $"/api/v1/streaming/offers/video/{_fileId}";

    private static MediaInfo MakeMediaInfo() =>
        new(
            "/synthetic/film.mp4",
            "mov,mp4,m4a,3gp,3g2,mj2",
            TimeSpan.FromSeconds(2520),
            6000,
            0,
            [],
            [],
            [],
            [],
            Ffprobe: JObject.Parse(Mp4Facts)
        );

    private void SetUpAnalyzer(Task<MediaInfo> answer) =>
        _analyzer
            .Setup(analyzer =>
                analyzer.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(answer);

    private void AddMovie()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Film"));
        File.WriteAllText(Path.Combine(_root, "Film", "synthetic film.mp4"), "synthetic");
        using MediaContext context = new();
        context.Folders.Add(
            new Folder
            {
                Id = _folderId,
                Path = _root,
                DriverId = Driver.SystemLocalDriverId,
            }
        );
        context.Movies.Add(
            new Movie
            {
                Id = MovieId,
                Title = "Synthetic Film",
                TitleSort = "synthetic film",
                LibraryId = NoMercyApiFactory.MovieLibraryId,
            }
        );
        context.LibraryMovie.Add(new(NoMercyApiFactory.MovieLibraryId, MovieId));
        context.VideoFiles.Add(
            new VideoFile
            {
                Id = _fileId,
                MovieId = MovieId,
                Filename = "/synthetic film.mp4",
                Folder = "/Film",
                HostFolder = HostFolder,
                Duration = "00:42:00",
                Languages = "[]",
                Quality = "1080",
                Share = _folderId.ToString(),
                Metadata = new()
                {
                    Type = MediaType.Movie,
                    Filename = "/synthetic film.mp4",
                    Folder = "/Film",
                    HostFolder = HostFolder,
                },
            }
        );
        context.SaveChanges();
    }

    private async Task<JToken?> ReadWatchOfferAsync()
    {
        HttpResponseMessage response = await _viewer.GetAsync($"/api/v1/movie/{MovieId}/watch");
        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JArray.Parse(body).Should().ContainSingle().Subject["offer"];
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
    public async Task OfferRoute_OfAnUnprobedMp4_ProbesItAndGivesItsVersion()
    {
        JObject offer = await ReadOfferAsync();

        JToken version = offer["versions"]!.Should().ContainSingle().Subject;
        version.Value<string>("container").Should().Be("mp4");
        version["video"]!.Value<int>("height").Should().Be(1080);
        offer["targets"].Should().NotBeEmpty();
    }

    [Fact]
    public async Task Watch_OfAnUnprobedMp4_CarriesTheOffer()
    {
        JToken? offer = await ReadWatchOfferAsync();

        offer?.Value<string>("file_id").Should().Be(_fileId.ToString());
        offer.Should().NotBeNull();
    }

    [Fact]
    public async Task Watch_WhenTheProbeIsSlow_GoesWithoutAnOfferAndTheRouteHasItLater()
    {
        TaskCompletionSource<MediaInfo> slow = new();
        SetUpAnalyzer(slow.Task);

        JToken? offer = await ReadWatchOfferAsync();
        slow.SetResult(MakeMediaInfo());
        JObject later = await ReadOfferAsync();

        offer.Should().BeNull();
        later.Value<string>("file_id").Should().Be(_fileId.ToString());
        _analyzer.Invocations.Should().ContainSingle();
    }
}
