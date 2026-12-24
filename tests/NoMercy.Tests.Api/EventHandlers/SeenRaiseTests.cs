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

using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Database.Models.Media;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.EventHandlers;

/// <summary>A seen mark set or taken away is told, so the one card that shows the title loads again.</summary>
[Trait("Category", "Unit")]
public sealed class SeenRaiseTests
{
    private static readonly FavoriteRequest Film = new()
    {
        Id = "603",
        Type = MediaTypes.MovieMediaType,
    };

    private readonly InMemoryEventBus _bus = new();
    private readonly List<(Guid User, string Type, string Id, bool Seen)> _told = [];

    public SeenRaiseTests() =>
        _bus.Subscribe<VideoItemSeenEvent>(
            (marked, _) =>
            {
                _told.Add((marked.UserId, marked.ItemType, marked.ItemId, marked.Seen));
                return Task.CompletedTask;
            }
        );

    private UserDataController Over(InMemoryMedia media) =>
        ContinueWatchingRaiseTests.Controller(media, _bus);

    [Fact]
    public async Task A_film_marked_as_seen_is_told()
    {
        using InMemoryMedia media = new(new VideoFile { Id = Ulid.NewUlid(), MovieId = 603 });

        IActionResult result = await Over(media).MarkSeen(Film);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(
            [(ContinueWatchingRaiseTests.Owner, MediaTypes.MovieMediaType, "603", true)],
            _told
        );
    }

    [Fact]
    public async Task A_film_marked_as_unseen_is_told()
    {
        using InMemoryMedia media = new();

        IActionResult result = await Over(media).ClearSeen(Film);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(
            [(ContinueWatchingRaiseTests.Owner, MediaTypes.MovieMediaType, "603", false)],
            _told
        );
    }

    [Fact]
    public async Task A_film_without_a_file_cannot_be_seen_and_tells_nothing()
    {
        using InMemoryMedia media = new();

        IActionResult result = await Over(media).MarkSeen(Film);

        Assert.IsNotType<OkObjectResult>(result);
        Assert.Empty(_told);
    }
}
