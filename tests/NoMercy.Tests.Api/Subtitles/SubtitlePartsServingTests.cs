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

using System.IO.Compression;
using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Middleware;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Subtitles;

/// <summary>The parts beside the whole file, through the whole server: sign-in, compression, field.</summary>
public sealed class SubtitlePartsServingTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private const string Name = "Made.Up.eng.full.ass";

    private readonly NoMercyApiFactory _factory;
    private readonly string _folder;
    private readonly byte[] _script;

    public SubtitlePartsServingTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _folder = Directory.CreateTempSubdirectory("nm-subtitle-serving-").FullName;
        string lines = string.Concat(
            Enumerable
                .Range(0, 100)
                .Select(i => $"Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,line {i}\n")
        );
        _script = System.Text.Encoding.UTF8.GetBytes(
            "[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"
                + lines
        );
        File.WriteAllBytes(Path.Combine(_folder, Name), _script);
        _factory
            .Services.GetRequiredService<IServedFolderRegistry>()
            .Add(NoMercyApiFactory.MovieFolderId, NoMercyApiFactory.UnscopedLocalDriverId, _folder);
    }

    public void Dispose()
    {
        _factory
            .Services.GetRequiredService<IServedFolderRegistry>()
            .Remove(NoMercyApiFactory.MovieFolderId);
        Directory.Delete(_folder, recursive: true);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, bool signedIn = true)
    {
        HttpClient client = _factory.CreateClient();
        client = signedIn ? client.AsAuthenticated() : client.AsUnauthenticated();
        using HttpRequestMessage request = new(
            HttpMethod.Get,
            $"/{NoMercyApiFactory.MovieFolderId}/{path}"
        );
        request.Headers.Add("Accept-Encoding", "gzip");
        return await client.SendAsync(request);
    }

    [Theory]
    [InlineData("/parts")]
    [InlineData("/parts?from=0")]
    public async Task Get_Parts_AreCompressed(string part)
    {
        using HttpResponseMessage response = await GetAsync(Name + part);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().Equal("gzip");
        await using GZipStream unzipped = new(
            await response.Content.ReadAsStreamAsync(),
            CompressionMode.Decompress
        );
        using StreamReader reader = new(unzipped);
        JObject.Parse(await reader.ReadToEndAsync()).Value<int>("contract").Should().Be(1);
    }

    [Fact]
    public async Task Get_TheWholeFile_IsUnchangedAndNotCompressed()
    {
        using HttpResponseMessage response = await GetAsync(Name);

        response.Content.Headers.ContentEncoding.Should().BeEmpty();
        response.Content.Headers.ContentLength.Should().Be(_script.Length);
        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(_script);
    }

    [Fact]
    public async Task Get_PartsWithoutSignIn_IsRefusedLikeTheWholeFile()
    {
        using HttpResponseMessage whole = await GetAsync(Name, signedIn: false);
        using HttpResponseMessage parts = await GetAsync(Name + "/parts", signedIn: false);

        whole.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        parts.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void ListTracks_AnAssSubtitle_NamesItsPartsAndKeepsItsFile()
    {
        VideoFile videoFile = new()
        {
            Share = "share",
            Folder = "/Made Up",
            Filename = "/Made.Up.m3u8",
            Subtitles =
                """[{"language":"eng","type":"full","ext":"ass"},{"language":"eng","type":"sdh","ext":"vtt"}]""",
        };

        List<VideoTrack> tracks = VideoPlaylistResponseDto.ListTracks(videoFile);

        VideoTrack ass = tracks.Single(track => track.Ext == "ass");
        ass.File.Should().Be("/share/Made%20Up/subtitles/Made.Up.eng.full.ass");
        ass.Windows.Should().Be("/share/Made%20Up/subtitles/Made.Up.eng.full.ass/parts");
        tracks.Single(track => track.Ext == "vtt").Windows.Should().BeNull();
    }
}
