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
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services.Video;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Common.Contracts.Handshake;
using Xunit;

namespace NoMercy.Tests.Api.Media;

[Trait("Category", "Media")]
public sealed class PlaybackOffersTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private static readonly string MovieWatch = $"/api/v1/movie/{WatchTitles.MovieId}/watch";

    private static readonly SpeedIndex Measured = new(
        new() { [new(VideoCodecType.H264, "libx264", 1920, null)] = new(120, 5, default) }
    );

    private readonly WebApplicationFactory<Service.Startup> _host;
    private readonly HttpClient _viewer;
    private readonly HttpClient _otherUser;
    private readonly WatchTitles _titles;

    public PlaybackOffersTests(NoMercyApiFactory factory)
    {
        _host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton(
                    Mock.Of<ISpeedIndexProvider>(provider => provider.Current == Measured)
                )
            )
        );
        _viewer = _host.CreateClient().AsAuthenticated();
        _otherUser = _host.CreateClient().AsSecondaryUser();
        _titles = new();
        _titles.ProbeFiles();
    }

    public void Dispose()
    {
        _titles.Dispose();
        _host.Dispose();
    }

    private async Task<string> ReadAsync(string url)
    {
        HttpResponseMessage response = await _viewer.GetAsync(url);
        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return body;
    }

    [Theory]
    [MemberData(nameof(WatchTitles.Answers), MemberType = typeof(WatchTitles))]
    public async Task Watch_WithOffers_DiffersFromTheTextOfBeforeOnlyByTheNewField(
        string name,
        string url
    )
    {
        string answer = await ReadAsync(url);

        string stripped = answer;
        foreach (JToken item in JArray.Parse(answer))
        {
            // The master playlist of the extra does not exist, so nothing certain can be said.
            bool hasMissingMaster = item.Value<string>("file")?.EndsWith(".m3u8") is true;
            (item["offer"] is null).Should().Be(hasMissingMaster, item.Value<string>("title"));
            if (item["offer"] is not { } offerField)
                continue;

            string offer = offerField.ToString(Formatting.None);
            HandshakeContract.FindOfferErrors(offer).Should().BeEmpty();
            offerField.Value<string>("file_id").Should().Be(item.Value<string>("video_id"));
            stripped = stripped.Replace($",\"offer\":{offer}", "");
        }
        WatchAnswerSnapshotTests
            .WithoutSubtitleWindows(stripped)
            .Should()
            .Be(WatchAnswerSnapshotTests.ReadSnapshot(name));
    }

    [Theory]
    [InlineData("movie", WatchTitles.MovieId, 1)]
    [InlineData("tv", WatchTitles.ShowId, 3)]
    [InlineData("collection", WatchTitles.CollectionId, 1)]
    public async Task HubPlaylist_OfProbedFiles_HasNoOffer(string type, int listId, int count)
    {
        using IServiceScope scope = _host.Services.CreateScope();
        VideoPlaylistManager manager =
            scope.ServiceProvider.GetRequiredService<VideoPlaylistManager>();

        (VideoPlaylistResponseDto? item, List<VideoPlaylistResponseDto> playlist) =
            await manager.GetPlaylist(
                TestAuthHandler.DefaultUserId,
                type,
                listId.ToString(),
                itemId: null,
                language: "en",
                country: "US"
            );

        playlist.Should().HaveCount(count);
        JsonConvert.SerializeObject(new { item, playlist }).Should().NotContain("\"offer\"");
    }

    [Fact]
    public async Task VideoOffer_IsTheOfferOfTheWatchAnswer()
    {
        JToken item = JArray.Parse(await ReadAsync(MovieWatch))[0];

        string offer = await ReadAsync($"/api/v1/streaming/offers/video/{item["video_id"]}");

        offer.Should().Be(item["offer"]?.ToString(Formatting.None));
    }

    [Fact]
    public async Task FileTracks_AreTheTracksOfTheWatchAnswer()
    {
        JToken item = JArray.Parse(await ReadAsync(MovieWatch))[0];

        string tracks = await ReadAsync(
            $"/api/v1/streaming/offers/files/{item["video_id"]}/tracks"
        );

        JArray
            .Parse(tracks)
            .Select(track => track.Value<string>("kind"))
            .Should()
            .Contain(["subtitles", "chapters", "fonts", "sprite", "thumbnails"]);
        tracks.Should().Be(item["tracks"]?.ToString(Formatting.None));
    }

    [Fact]
    public async Task OfferRoutes_FileOfALibraryTheUserCannotOpen_AnswerAsForAFileThatDoesNotExist()
    {
        JToken item = JArray.Parse(await ReadAsync(MovieWatch))[0];
        string[] ids = [item.Value<string>("video_id") ?? "", Ulid.NewUlid().ToString()];

        foreach (string id in ids)
        {
            HttpResponseMessage offer = await _otherUser.GetAsync(
                $"/api/v1/streaming/offers/video/{id}"
            );
            HttpResponseMessage tracks = await _otherUser.GetAsync(
                $"/api/v1/streaming/offers/files/{id}/tracks"
            );

            offer.StatusCode.Should().Be(HttpStatusCode.NotFound);
            tracks.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }
}
