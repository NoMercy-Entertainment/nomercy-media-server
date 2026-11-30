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
using FluentAssertions;
using ImageMagick;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Images;

[Trait("Category", "Characterization")]
public class ImageRenditionBoundsTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private const string TypeFolder = "boundstype";

    private readonly HttpClient _client;
    private readonly List<string> _sources = [];
    private readonly HashSet<string> _renditionsBefore;

    public ImageRenditionBoundsTests(NoMercyApiFactory factory)
    {
        _client = factory.CreateClient().AsAuthenticated();
        Directory.CreateDirectory(Path.Join(AppFiles.ImagesPath, TypeFolder));
        Directory.CreateDirectory(AppFiles.TempImagesPath);
        _renditionsBefore = Directory.GetFiles(AppFiles.TempImagesPath).ToHashSet();
    }

    public void Dispose()
    {
        foreach (string file in _sources.Concat(NewRenditions()))
            File.Delete(file);
    }

    private string[] NewRenditions() =>
        Directory
            .GetFiles(AppFiles.TempImagesPath)
            .Where(file => !_renditionsBefore.Contains(file))
            .ToArray();

    // Noise keeps the file larger in bytes than any asked width; a smaller file is served as it is.
    private string CreateSource()
    {
        string name = $"bounds_{Guid.NewGuid():N}.png";
        string file = Path.Join(AppFiles.ImagesPath, TypeFolder, name);
        WriteNoise(file, 200, 100);
        _sources.Add(file);
        return name;
    }

    private static void WriteNoise(string file, uint width, uint height)
    {
        MagickReadSettings settings = new() { Width = width, Height = height };
        using MagickImage image = new("plasma:fractal", settings);
        image.Write(file, MagickFormat.Png);
    }

    private async Task<(uint Width, uint Height)> SizeOf(string name, string query)
    {
        using HttpRequestMessage request = new(
            HttpMethod.Get,
            $"/images/{TypeFolder}/{name}?{query}"
        );
        // Every call has to reach the controller, not the in-memory response cache.
        request.Headers.CacheControl = new() { NoCache = true };
        HttpResponseMessage response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        MagickImageInfo info = new(await response.Content.ReadAsByteArrayAsync());
        return (info.Width, info.Height);
    }

    [Theory]
    [InlineData("width=5000", 3840u, 1920u)]
    [InlineData("width=0", 1u, 1u)]
    [InlineData("width=40&aspect_ratio=100", 40u, 160u)]
    [InlineData("width=40&aspect_ratio=0.001", 40u, 10u)]
    [InlineData("width=40&aspect_ratio=-3", 40u, 20u)]
    [InlineData("width=40&aspect_ratio=NaN", 40u, 20u)]
    [InlineData("width=1000&aspect_ratio=1.0049", 1000u, 1000u)]
    [InlineData("width=2000&aspect_ratio=4", 1440u, 5760u)]
    public async Task Image_OutOfRangeSize_IsClamped(
        string query,
        uint expectedWidth,
        uint expectedHeight
    )
    {
        string name = CreateSource();

        (uint Width, uint Height) size = await SizeOf(name, query);

        size.Should().Be((expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData("width=3840", 3840u, 1920u)]
    [InlineData("width=60&type=avif", 60u, 30u)]
    [InlineData("width=100&type=webp", 100u, 50u)]
    [InlineData("width=250&type=jpeg", 250u, 125u)]
    [InlineData("width=500&type=avif", 500u, 250u)]
    [InlineData("width=96&type=png&aspect_ratio=1", 96u, 96u)]
    [InlineData("width=128&type=png&aspect_ratio=1", 128u, 128u)]
    [InlineData("width=192&type=png&aspect_ratio=1", 192u, 192u)]
    [InlineData("width=256&type=png&aspect_ratio=1", 256u, 256u)]
    [InlineData("width=384&type=png&aspect_ratio=1", 384u, 384u)]
    [InlineData("width=512&type=png&aspect_ratio=1", 512u, 512u)]
    public async Task Image_ClientQuery_KeepsItsSize(
        string query,
        uint expectedWidth,
        uint expectedHeight
    )
    {
        string name = CreateSource();

        (uint Width, uint Height) size = await SizeOf(name, query);

        size.Should().Be((expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData("width=30", "width=30&anything=1")]
    [InlineData("width=3840", "width=9000")]
    [InlineData("width=30&aspect_ratio=1", "width=30&aspect_ratio=1.001")]
    [InlineData("width=30&type=jpg", "width=30&type=JPEG")]
    [InlineData("width=30", "width=30&type=unknown")]
    [InlineData("width=30", "width=30&type=gif")]
    [InlineData("width=30&type=avif", "width=30&type=avif&quality=75")]
    [InlineData("width=30&quality=1", "width=30&quality=-5")]
    public async Task Image_EquivalentQueries_ShareOneCacheFile(string first, string second)
    {
        string name = CreateSource();

        await SizeOf(name, first);
        await SizeOf(name, second);

        NewRenditions().Should().ContainSingle();
    }

    [Fact]
    public async Task Image_ReplacedSource_GetsANewRendition()
    {
        string name = CreateSource();
        await SizeOf(name, "width=10");
        WriteNoise(_sources[0], 120, 120);

        (uint Width, uint Height) size = await SizeOf(name, "width=10");

        size.Should().Be((10u, 10u));
    }

    [Theory]
    [InlineData("gif")]
    [InlineData("tiff")]
    [InlineData("bmp")]
    public async Task Image_UnknownFormat_BecomesPng(string type)
    {
        string name = CreateSource();

        HttpResponseMessage response = await _client.GetAsync(
            $"/images/{TypeFolder}/{name}?width=10&type={type}"
        );

        response.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        new MagickImageInfo(await response.Content.ReadAsByteArrayAsync())
            .Format.Should()
            .Be(MagickFormat.Png);
    }

    [Fact]
    public async Task DeleteCache_WithAnExtraParameter_DeletesTheRenditionTheGetWrote()
    {
        string name = CreateSource();
        await SizeOf(name, "width=15");

        HttpResponseMessage response = await _client.DeleteAsync(
            $"/images/{TypeFolder}/{name}?width=15&other=2"
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        NewRenditions().Should().BeEmpty();
    }
}
