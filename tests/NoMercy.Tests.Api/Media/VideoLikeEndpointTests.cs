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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Controllers;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.DTOs.Common;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Movies;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Shows;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>A like or favorite on a title publishes one VideoItemLikedEvent with the user's id.</summary>
[Trait("Category", "Unit")]
public sealed class VideoLikeEndpointTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static T Wire<T>(T controller)
        where T : ControllerBase
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy
            .Setup(value =>
                value.Holds(It.IsAny<ClaimsPrincipal?>(), MediaPermissionKeys.MediaRead)
            )
            .Returns(true);
        ServiceCollection services = new();
        services.AddSingleton(policy.Object);

        controller.ControllerContext = new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
                User = new(
                    new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, Owner.ToString())],
                        "test"
                    )
                ),
            },
        };
        return controller;
    }

    private static async Task<VideoItemLikedEvent> Published(
        Func<IEventBus, Task<IActionResult>> like
    )
    {
        List<VideoItemLikedEvent> seen = [];
        InMemoryEventBus bus = new();
        bus.Subscribe<VideoItemLikedEvent>(
            (liked, _) =>
            {
                seen.Add(liked);
                return Task.CompletedTask;
            }
        );

        IActionResult result = await like(bus);

        result.Should().BeOfType<OkObjectResult>();
        return seen.Should().ContainSingle().Subject;
    }

    [Fact]
    public async Task Movie_like_publishes_the_event()
    {
        using InMemoryMedia media = new(new Movie { Id = 11, Title = "Liked Movie" });

        VideoItemLikedEvent liked = await Published(bus =>
            Wire(
                    new MoviesController(
                        new(media),
                        new(media, NullLogger<MovieEdits>.Instance),
                        new(media),
                        null!,
                        null!,
                        null!,
                        null!,
                        bus,
                        NullLogger<MoviesController>.Instance
                    )
                )
                .Like(11, new() { Value = true })
        );

        (liked.UserId, liked.ItemId, liked.ItemType, liked.Liked)
            .Should()
            .Be((Owner, "11", "movie", true));
        media
            .CreateDbContext()
            .MovieUser.Any(row => row.MovieId == 11 && row.UserId == Owner)
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task Tv_like_publishes_the_event()
    {
        using InMemoryMedia media = new();

        VideoItemLikedEvent liked = await Published(bus =>
            Wire(
                    new TvShowsController(
                        new(media),
                        new(media),
                        new(media),
                        null!,
                        null!,
                        null!,
                        bus,
                        Mock.Of<IMediaTypeClassifier>(),
                        NullLogger<TvShowsController>.Instance
                    )
                )
                .Like(12, new() { Value = false })
        );

        (liked.UserId, liked.ItemId, liked.ItemType, liked.Liked)
            .Should()
            .Be((Owner, "12", "tv", false));
    }

    [Fact]
    public async Task Collection_like_publishes_the_event()
    {
        Mock<ICollectionRepository> repository = new();
        repository
            .Setup(value => value.LikeAsync(13, Owner, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        VideoItemLikedEvent liked = await Published(bus =>
            Wire(
                    new CollectionsController(
                        repository.Object,
                        null!,
                        null!,
                        null!,
                        bus,
                        NullLogger<CollectionsController>.Instance
                    )
                )
                .Like(13, new() { Value = true })
        );

        (liked.UserId, liked.ItemId, liked.ItemType, liked.Liked)
            .Should()
            .Be((Owner, "13", "collection", true));
    }

    [Fact]
    public async Task Special_like_publishes_the_event()
    {
        Ulid id = Ulid.NewUlid();
        Mock<ISpecialRepository> repository = new();
        repository
            .Setup(value => value.LikeSpecialAsync(id, Owner, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NoMercy.Database.Models.TvShows.Special { Title = "Special" });

        VideoItemLikedEvent liked = await Published(bus =>
            Wire(
                    new SpecialController(
                        repository.Object,
                        null!,
                        bus,
                        NullLogger<SpecialController>.Instance
                    )
                )
                .Like(id, new() { Value = true })
        );

        (liked.UserId, liked.ItemId, liked.ItemType, liked.Liked)
            .Should()
            .Be((Owner, id.ToString(), "special", true));
    }
}
