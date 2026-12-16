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
using NoMercy.Database.Queries.Playlists;
using NoMercy.Events;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The list page offers a delete that runs today's delete route; that route tells the owner the lists changed.</summary>
[Trait("Category", "MediaPages")]
public class ListDeleteActionTests
{
    private static readonly BudgetDatabase Source = MediaPageCatalog.Catalog;

    private static readonly Guid Owner = BudgetDatabase.Caller;

    private static async Task<UiAction> DeleteOfTheListName()
    {
        ListPageController page = new(new PlaylistItemQueries(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };
        NMTextField field = Assert.IsType<NMTextField>(
            await page.ListName(MediaPageCatalog.ListId.ToString())
        );

        Assert.Contains(ListNameFields.DeleteId, (field.Actions ?? []).Select(action => action.Id));

        return field.Actions!.Single(action => action.Id == ListNameFields.DeleteId);
    }

    private static UserPlaylistsController Route(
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
    public async Task ListName_OffersADestructiveDeleteOfThatListThroughTheDeleteRoute()
    {
        UiAction delete = await DeleteOfTheListName();

        Assert.Equal(
            ("request", "DELETE", $"/playlists/{MediaPageCatalog.ListId}"),
            (delete.Action.Kind, delete.Action.Method, delete.Action.Target)
        );
        Assert.True(delete.IsDestructive);
        Assert.NotNull(delete.Action.Confirm);
    }

    [Fact]
    public async Task Delete_RunsTheWritePathAndTheOwnerGetsTheVideoListChange()
    {
        Guid listId = Guid.Parse((await DeleteOfTheListName()).Action.Target!.Split('/')[^1]);
        Mock<IUserPlaylistRepository> repository = new();
        repository
            .Setup(r => r.DeletePlaylistAsync(listId, Owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using VideoListChange change = new(bus, publisher.Object);

        IActionResult result = await Route(repository, bus).Destroy(listId);

        Assert.IsType<OkObjectResult>(result);
        publisher.Verify(
            p =>
                p.ToUser(
                    Owner.ToString(),
                    It.Is<Change>(c =>
                        c.Changed != null && c.Changed.SequenceEqual(new[] { "VideoList" })
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Delete_OfAListTheCallerDoesNotOwn_IsTheOldNotFoundAndChangesNothing()
    {
        Guid listId = Guid.NewGuid();
        Mock<IUserPlaylistRepository> repository = new();
        repository
            .Setup(r => r.DeletePlaylistAsync(listId, Owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using VideoListChange change = new(bus, publisher.Object);

        IActionResult result = await Route(repository, bus).Destroy(listId);

        Assert.Equal(404, ((ObjectResult)result).StatusCode);
        publisher.VerifyNoOtherCalls();
    }
}
