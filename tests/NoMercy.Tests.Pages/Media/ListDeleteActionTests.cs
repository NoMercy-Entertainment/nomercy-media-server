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
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Events;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The list page offers a delete that runs today's delete route; that route tells the owner the lists changed.</summary>
[Trait("Category", "MediaPages")]
public class ListDeleteActionTests
{
    private static readonly BudgetDatabase Source = MediaPageCatalog.Catalog;

    private static readonly Guid Owner = BudgetDatabase.Caller;

    private static async Task<UiAction> DeleteOfTheTitle()
    {
        ListPageController page = new(new PlaylistItemQueries(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };
        NMPageTitle title = Assert.IsType<NMPageTitle>(
            await page.Title(MediaPageCatalog.ListId.ToString())
        );

        Assert.Equal("Weekend", title.Title?.Key);

        return Assert.Single(title.Actions ?? [], action => action.Id == ListActions.DeleteId);
    }

    private static UserPlaylistsController Route(InMemoryMedia media, InMemoryEventBus bus) =>
        new(new UserPlaylistQueries(media), new UserPlaylistEdits(media), bus)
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
    public async Task Title_OffersADestructiveDeleteOfThatListThroughTheDeleteRoute()
    {
        UiAction delete = await DeleteOfTheTitle();

        Assert.Equal(
            ("request", "DELETE", $"/playlists/{MediaPageCatalog.ListId}"),
            (delete.Action.Kind, delete.Action.Method, delete.Action.Target)
        );
        Assert.Equal("/lists", delete.Action.ThenOpen);
        Assert.True(delete.IsDestructive);
        Assert.NotNull(delete.Action.Confirm);
    }

    [Fact]
    public async Task Delete_RunsTheWritePathAndTheOwnerGetsTheVideoListChange()
    {
        Guid listId = Guid.Parse((await DeleteOfTheTitle()).Action.Target!.Split('/')[^1]);
        using InMemoryMedia media = new(
            new UserPlaylist
            {
                Id = listId,
                UserId = Owner,
                Name = "Weekend",
            }
        );
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using VideoListChange change = new(bus, publisher.Object);

        IActionResult result = await Route(media, bus).Destroy(listId);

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
        using InMemoryMedia media = new();
        InMemoryEventBus bus = new();
        Mock<IChangePublisher> publisher = new();
        using VideoListChange change = new(bus, publisher.Object);

        IActionResult result = await Route(media, bus).Destroy(listId);

        Assert.Equal(404, ((ObjectResult)result).StatusCode);
        publisher.VerifyNoOtherCalls();
    }
}
