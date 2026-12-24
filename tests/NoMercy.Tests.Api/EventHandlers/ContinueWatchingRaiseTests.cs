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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Progress;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Api.Authorization;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

[Trait("Category", "Unit")]
public sealed class ContinueWatchingRaiseTests
{
    private const int Movie = 603;
    internal static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    internal static UserDataController Controller(InMemoryMedia media, InMemoryEventBus bus) =>
        new(
            Mock.Of<IHomeRepository>(),
            new UserDataQueries(media),
            new UserDataEdits(media),
            new WatchHistoryQueries(media),
            new WatchHistoryEdits(media),
            bus,
            NullLogger<UserDataController>.Instance
        )
        {
            ControllerContext = AuthorizedRequest.Holding(Owner, MediaPermissionKeys.HistoryWrite),
        };

    private static List<Guid> ToldBy(InMemoryEventBus bus)
    {
        List<Guid> told = [];
        bus.Subscribe<ContinueWatchingRemovedEvent>(
            (removed, _) =>
            {
                told.Add(removed.UserId);
                return Task.CompletedTask;
            }
        );
        return told;
    }

    [Fact]
    public async Task A_removed_title_raises_the_removal_for_the_caller()
    {
        using InMemoryMedia media = new(
            new UserData
            {
                UserId = Owner,
                Type = MediaTypes.MovieMediaType,
                MovieId = Movie,
                VideoFileId = Ulid.NewUlid(),
            }
        );
        InMemoryEventBus bus = new();
        List<Guid> told = ToldBy(bus);

        IActionResult result = await Controller(media, bus)
            .RemoveContinue(new() { Id = $"{Movie}", Type = MediaTypes.MovieMediaType });

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal([Owner], told);
    }

    [Fact]
    public async Task A_title_that_was_not_in_the_row_raises_nothing()
    {
        using InMemoryMedia media = new();
        InMemoryEventBus bus = new();
        List<Guid> told = ToldBy(bus);

        IActionResult result = await Controller(media, bus)
            .RemoveContinue(new() { Id = $"{Movie}", Type = MediaTypes.MovieMediaType });

        IStatusCodeActionResult answer = Assert.IsAssignableFrom<IStatusCodeActionResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, answer.StatusCode);
        Assert.Empty(told);
    }
}
