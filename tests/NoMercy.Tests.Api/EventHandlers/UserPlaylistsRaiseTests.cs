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
using Moq;
using NoMercy.Api.Controllers.V1.Playlists;
using NoMercy.Data.Repositories;
using NoMercy.Events;
using NoMercy.Events.Media;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

[Trait("Category", "Unit")]
public sealed class UserPlaylistsRaiseTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static UserPlaylistsController Controller(
        Mock<IUserPlaylistRepository> repository,
        InMemoryEventBus bus
    ) =>
        new(repository.Object, bus)
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new(
                        new ClaimsIdentity(
                            [new(ClaimTypes.NameIdentifier, Owner.ToString())],
                            "test"
                        )
                    ),
                },
            },
        };

    [Fact]
    public async Task Create_a_list_raises_the_list_change_for_the_caller()
    {
        Guid listId = Guid.NewGuid();
        Mock<IUserPlaylistRepository> repository = new();
        repository
            .Setup(value =>
                value.CreatePlaylistAsync(
                    Owner,
                    "Weekend",
                    null,
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(listId);
        InMemoryEventBus bus = new();
        List<VideoListChangedEvent> raised = [];
        bus.Subscribe<VideoListChangedEvent>(
            (changed, _) =>
            {
                raised.Add(changed);
                return Task.CompletedTask;
            }
        );

        IActionResult result = await Controller(repository, bus).Create(new() { Name = "Weekend" });

        Assert.IsType<OkObjectResult>(result);
        VideoListChangedEvent change = Assert.Single(raised);
        Assert.Equal(Owner, change.UserId);
        Assert.Equal(listId, change.ListId);
    }

    [Fact]
    public async Task Edit_a_list_raises_the_list_change_for_the_caller()
    {
        Guid listId = Guid.NewGuid();
        Mock<IUserPlaylistRepository> repository = new();
        repository
            .Setup(value =>
                value.UpdatePlaylistAsync(
                    listId,
                    Owner,
                    "Renamed",
                    null,
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);
        InMemoryEventBus bus = new();
        List<VideoListChangedEvent> raised = [];
        bus.Subscribe<VideoListChangedEvent>(
            (changed, _) =>
            {
                raised.Add(changed);
                return Task.CompletedTask;
            }
        );

        IActionResult result = await Controller(repository, bus)
            .Edit(listId, new() { Name = "Renamed" });

        Assert.IsType<OkObjectResult>(result);
        VideoListChangedEvent change = Assert.Single(raised);
        Assert.Equal(Owner, change.UserId);
        Assert.Equal(listId, change.ListId);
    }

    [Fact]
    public async Task Destroy_a_list_raises_the_list_change_for_the_caller()
    {
        Guid listId = Guid.NewGuid();
        Mock<IUserPlaylistRepository> repository = new();
        repository
            .Setup(value => value.DeletePlaylistAsync(listId, Owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        InMemoryEventBus bus = new();
        List<VideoListChangedEvent> raised = [];
        bus.Subscribe<VideoListChangedEvent>(
            (changed, _) =>
            {
                raised.Add(changed);
                return Task.CompletedTask;
            }
        );

        await Controller(repository, bus).Destroy(listId);

        VideoListChangedEvent change = Assert.Single(raised);
        Assert.Equal(Owner, change.UserId);
        Assert.Equal(listId, change.ListId);
    }
}
