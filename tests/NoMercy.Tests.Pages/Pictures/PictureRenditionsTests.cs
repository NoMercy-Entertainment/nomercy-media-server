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

using ImageMagick;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.NmSystem.Images;
using NoMercy.Pages.Pictures;
using NoMercy.Pages.Problems;
using NoMercy.Problems;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Pages.Pictures;

[Trait("Category", "Unit")]
public sealed class PictureRenditionsTests
{
    private static readonly string Source = Path.Join("/pictures-source", "original", "poster.jpg");

    private readonly Mock<IStorage> _storage = new();
    private readonly Mock<IImageService> _images = new();
    private PictureOptions _options = new()
    {
        SourceRoot = "/pictures-source",
        CacheRoot = "/pictures-cache",
    };

    public PictureRenditionsTests()
    {
        _images.Setup(images => images.Parse("webp")).Returns(MagickFormat.WebP);
        _images
            .Setup(images => images.ResizeMagickNet(Source, It.IsAny<int?>(), null, "webp", null))
            .Returns(([1, 2, 3], "image/webp"));
    }

    private PictureRenditions Renditions() => new(_storage.Object, _images.Object, _options);

    [Fact]
    public async Task A_width_between_two_sizes_is_resized_to_the_next_size_of_that_screen_class_and_cached()
    {
        _storage.Setup(storage => storage.Exists(Source)).Returns(true);

        Picture picture = await Renditions()
            .For("phone", 300, "original", "poster.jpg", CancellationToken.None);

        picture.Data.Should().Equal(1, 2, 3);
        picture.MimeType.Should().Be("image/webp");
        _images.Verify(
            images => images.ResizeMagickNet(Source, 342, null, "webp", null),
            Times.Once
        );
        _storage.Verify(
            storage =>
                storage.WriteAsync(
                    Path.Join("/pictures-cache", "original-342-poster.webp"),
                    It.IsAny<byte[]>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task The_sizes_of_a_screen_class_come_from_the_setting()
    {
        _options = _options with
        {
            Widths = new Dictionary<string, int[]> { ["phone"] = [120, 200] },
        };
        _storage.Setup(storage => storage.Exists(Source)).Returns(true);

        await Renditions().For("phone", 300, "original", "poster.jpg", CancellationToken.None);

        _images.Verify(
            images => images.ResizeMagickNet(Source, 200, null, "webp", null),
            Times.Once
        );
    }

    [Fact]
    public async Task A_cached_rendition_is_served_without_resizing_again()
    {
        string cached = Path.Join("/pictures-cache", "original-780-poster.webp");
        _storage.Setup(storage => storage.Exists(Source)).Returns(true);
        _storage.Setup(storage => storage.Exists(cached)).Returns(true);
        _storage
            .Setup(storage => storage.ReadAsync(cached, It.IsAny<CancellationToken>()))
            .ReturnsAsync([9]);

        Picture picture = await Renditions()
            .For("tv", 700, "original", "poster.jpg", CancellationToken.None);

        picture.Data.Should().Equal(9);
        _images.Verify(
            images =>
                images.ResizeMagickNet(
                    It.IsAny<string>(),
                    It.IsAny<int?>(),
                    It.IsAny<double?>(),
                    It.IsAny<string?>(),
                    It.IsAny<int?>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task An_unknown_screen_class_fails_with_its_catalogue_code()
    {
        Func<Task> asking = () =>
            Renditions().For("watch", 300, "original", "poster.jpg", CancellationToken.None);

        (await asking.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Picture.ScreenUnknown);
    }

    [Theory]
    [InlineData("original", "../secrets.json")]
    [InlineData("original", "..")]
    [InlineData("..", "poster.jpg")]
    [InlineData("original", "sub\\poster.jpg")]
    public async Task A_name_that_leaves_its_folder_is_not_found_and_never_reaches_storage(
        string type,
        string name
    )
    {
        Func<Task> asking = () =>
            Renditions().For("phone", 300, type, name, CancellationToken.None);

        (await asking.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Picture.NotFound);
        _storage.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_source_is_not_found()
    {
        Func<Task> asking = () =>
            Renditions().For("phone", 300, "original", "poster.jpg", CancellationToken.None);

        (await asking.Should().ThrowAsync<ServerError>())
            .Which.Code.Should()
            .Be(ProblemCatalogue.Picture.NotFound);
    }

    [Fact]
    public async Task A_served_picture_carries_the_long_cache_header_of_the_setting()
    {
        _storage.Setup(storage => storage.Exists(Source)).Returns(true);
        _options = _options with { CacheFor = TimeSpan.FromDays(2) };
        DefaultHttpContext http = new();

        await PicturesEndpoint.Serve(
            "phone",
            300,
            "original",
            "poster.jpg",
            http,
            Renditions(),
            _options
        );

        http.Response.Headers.CacheControl.ToString()
            .Should()
            .Be("public, max-age=172800, immutable");
    }

    [Fact]
    public async Task A_failed_picture_answers_the_problem_and_is_never_cached()
    {
        DefaultHttpContext http = new()
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        http.Request.Path = "/pictures/phone/300/original/poster.jpg";
        http.Response.Body = new MemoryStream();
        Mock<EndpointFilterInvocationContext> invocation = new();
        invocation.SetupGet(context => context.HttpContext).Returns(http);

        object? result = await new ServerErrorEndpointFilter().InvokeAsync(
            invocation.Object,
            _ => throw new ServerError(ProblemCatalogue.Picture.NotFound)
        );
        await ((IResult)result!).ExecuteAsync(http);

        http.Response.StatusCode.Should().Be(404);
        http.Response.ContentType.Should().StartWith("application/problem+json");
        http.Response.Headers.CacheControl.ToString().Should().Be("no-store");
        http.Response.Body.Position = 0;
        JObject body = JObject.Parse(await new StreamReader(http.Response.Body).ReadToEndAsync());
        body.Value<string>("code").Should().Be("server:picture/not-found");
    }
}
