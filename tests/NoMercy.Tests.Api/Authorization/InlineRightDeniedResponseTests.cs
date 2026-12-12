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

using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json;
using NoMercy.Api.Controllers.V1;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.Controllers.V1.Media.Subtitles;
using NoMercy.Api.Controllers.V1.Playlists;
using NoMercy.Api.Controllers.V1.Visualizers;
using NoMercy.Api.Services;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Data.Visualizers;
using NoMercy.Database.Models.Media;
using Xunit;
using JsonSerializer = System.Text.Json.JsonSerializer;
using MediaHomeController = NoMercy.Api.Controllers.V1.Media.HomeController;
using MusicAlbumsController = NoMercy.Api.Controllers.V1.Music.AlbumsController;
using MusicArtistsController = NoMercy.Api.Controllers.V1.Music.ArtistsController;
using MusicPlaylistsController = NoMercy.Api.Controllers.V1.Music.PlaylistsController;

namespace NoMercy.Tests.Api.Authorization;

/// <summary>An action that checks a named right in its body refuses a caller who does not hold it.</summary>
[Trait("Category", "Unit")]
public sealed class InlineRightDeniedResponseTests
{
    private const int Unauthenticated = 401;
    private const int Forbidden = 403;

    private static ControllerContext HoldingWhen(bool holds, string key) =>
        holds switch
        {
            true => Holding(key),
            false => Holding(),
        };

    private static ControllerContext Holding(params string[] keys)
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        foreach (string key in keys)
            policy.Setup(one => one.Holds(It.IsAny<ClaimsPrincipal?>(), key)).Returns(true);

        return new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = new ServiceCollection()
                    .AddSingleton(policy.Object)
                    .BuildServiceProvider(),
                User = new(
                    new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                        "test"
                    )
                ),
            },
        };
    }

    private static async Task AssertStatus(Task<IActionResult> action, int status)
    {
        IActionResult result = await action;

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(status);
    }

    [Fact]
    public async Task Collections_WithoutMediaRead_IsForbidden()
    {
        CollectionsController controller = new(
            null!,
            null!,
            null!,
            null!,
            null!,
            NullLogger<CollectionsController>.Instance
        )
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Collections(new()), Forbidden);
    }

    [Fact]
    public async Task Movie_WithoutMediaRead_IsForbidden()
    {
        MoviesController controller = new(
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            NullLogger<MoviesController>.Instance
        )
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Movie(1), Forbidden);
    }

    [Fact]
    public async Task Tv_WithoutMediaRead_IsForbidden()
    {
        TvShowsController controller = new(
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            NullLogger<TvShowsController>.Instance
        )
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Tv(1), Forbidden);
    }

    [Fact]
    public async Task SubtitleSearch_WithoutMediaRead_IsForbidden()
    {
        SubtitlesController controller = new(
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            NullLogger<SubtitlesController>.Instance
        )
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Search("movie", 1, null), Forbidden);
    }

    [Fact]
    public async Task UserDataIndex_WithoutMediaRead_IsUnauthenticated()
    {
        UserDataController controller = new(
            null!,
            null!,
            null!,
            NullLogger<UserDataController>.Instance
        )
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(Task.FromResult(controller.Index()), Unauthenticated);
    }

    [Fact]
    public async Task RemoveContinue_WithMediaReadButNotHistoryWrite_IsUnauthenticated()
    {
        UserDataController controller = new(
            null!,
            null!,
            null!,
            NullLogger<UserDataController>.Instance
        )
        {
            ControllerContext = Holding(MediaPermissionKeys.MediaRead),
        };

        await AssertStatus(controller.RemoveContinue(new()), Unauthenticated);
    }

    [Fact]
    public async Task UserPlaylists_WithoutPlaylistsManage_IsForbidden()
    {
        UserPlaylistsController controller = new(null!) { ControllerContext = Holding() };

        await AssertStatus(controller.Index(), Forbidden);
    }

    [Fact]
    public async Task MusicPlaylists_WithoutMusicRead_IsForbidden()
    {
        MusicPlaylistsController controller = new(null!, null!, null!, null!, null!)
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Index(), Forbidden);
    }

    [Fact]
    public async Task MusicArtists_WithoutMusicRead_IsForbidden()
    {
        MusicArtistsController controller = new(null!, null!, null!, null!, null!)
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Index("a", new()), Forbidden);
    }

    [Fact]
    public async Task MusicAlbum_WithoutMusicRead_IsForbidden()
    {
        MusicAlbumsController controller = new(null!, null!, null!, null!, null!)
        {
            ControllerContext = Holding(),
        };

        await AssertStatus(controller.Show(Guid.NewGuid()), Forbidden);
    }

    [Fact]
    public async Task SetupLibraries_WithoutLibraryRead_IsForbidden()
    {
        SetupController controller = SetupWith(Holding());

        await AssertStatus(controller.Libraries(), Forbidden);
    }

    [Fact]
    public async Task SetupMusicPlaylists_WithoutMusicRead_IsForbidden()
    {
        SetupController controller = SetupWith(Holding());

        await AssertStatus(controller.Index(), Forbidden);
    }

    [Theory]
    [InlineData(MediaPermissionKeys.UsersManage, "owner")]
    [InlineData(MediaPermissionKeys.LibraryManage, "manager")]
    [InlineData(MediaPermissionKeys.MediaRead, "allowed")]
    [InlineData(MediaPermissionKeys.OpticalUse, "optical_access")]
    public void SetupPermissions_ReportsOnlyTheFieldOfTheHeldRight(string held, string field)
    {
        SetupController controller = SetupWith(Holding(held));

        OkObjectResult ok = controller.Permissions().Should().BeOfType<OkObjectResult>().Subject;
        JsonElement body = JsonSerializer.SerializeToElement(ok.Value);

        string[] fields = ["owner", "manager", "allowed", "optical_access"];
        fields
            .ToDictionary(name => name, name => body.GetProperty(name).GetBoolean())
            .Should()
            .BeEquivalentTo(fields.ToDictionary(name => name, name => name == field));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VisualizerGet_PassesTheManageRightAsTheDisabledFlag(bool holds)
    {
        Ulid id = Ulid.NewUlid();
        Mock<IVisualizerRepository> repository = new();
        repository.Setup(one => one.GetAsync(id, holds)).ReturnsAsync((Visualizer?)null);
        VisualizersController controller = new(repository.Object)
        {
            ControllerContext = HoldingWhen(holds, MediaPermissionKeys.VisualizersManage),
        };

        await AssertStatus(controller.Get(id), 404);

        repository.Verify(one => one.GetAsync(id, holds), Times.Once);
    }

    [Theory]
    [InlineData(true, "Create your first library to get started.")]
    [InlineData(false, "Ask the server owner to add a library.")]
    public async Task EmptyHome_OffersLibraryCreationOnlyToWhoHoldsLibraryManage(
        bool holds,
        string message
    )
    {
        Mock<IHomeRepository> homeRepository = new();
        homeRepository
            .Setup(one =>
                one.GetHomeParallelDataAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(new HomeParallelData([], [], [], 0, 0, 0));
        MediaHomeController controller = new(
            NullLogger<MediaHomeController>.Instance,
            new HomeService(homeRepository.Object, null!, null!, null!),
            null!
        )
        {
            ControllerContext = HoldingWhen(holds, MediaPermissionKeys.LibraryManage),
        };

        IActionResult result = await controller.Home(new());

        JsonConvert
            .SerializeObject(result.Should().BeOfType<OkObjectResult>().Subject.Value)
            .Should()
            .Contain(message);
    }

    private static SetupController SetupWith(ControllerContext context) =>
        new(null!, null!, null!, null!, null!, null!, NullLogger<SetupController>.Instance)
        {
            ControllerContext = context,
        };
}
