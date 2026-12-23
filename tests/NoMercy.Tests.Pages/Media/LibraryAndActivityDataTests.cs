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
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Activity;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;
using NoMercy.Tests.Api.Dashboard;
using NoMercy.Tests.Api.Media;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The hero of the library pages on a TV, and the activity feed of the signed-in user.</summary>
[Trait("Category", "Libraries")]
public class LibraryAndActivityDataTests
{
    private static readonly BudgetDatabase NoTitles = new(movies: 0, shows: 0);

    [Fact]
    public async Task LibrariesPageController_Hero_StartsOnTheFirstCardOfTheFirstLibraryRow()
    {
        LibrariesPageController page = LibrariesPageSlotTests.Overview(Screen.Tv);

        NMHero? hero = await page.Hero();

        Assert.Equal("Alpha Film", hero?.Title);
        Assert.Equal("A made-up film.", hero?.Overview);
        Assert.Equal("/backdrop.jpg", hero?.Backdrop);
    }

    [Fact]
    public async Task LibrariesPageController_Hero_WithoutAnyTitle_IsEmpty()
    {
        LibrariesPageController page = LibrariesPageSlotTests.Overview(Screen.Tv, NoTitles);

        Assert.Null(await page.Hero());
    }

    [Fact]
    public async Task LibraryPageController_Hero_StartsOnTheFirstTitleOfTheLibrary()
    {
        LibraryPageController page = LibrariesPageSlotTests.OneLibraryIn(Screen.Tv, "en");

        NMHero? hero = await page.Hero(LibrariesGoldenTests.FilmsId);

        Assert.Equal("Film 0001", hero?.Title);
        Assert.Equal("/backdrop-1001.jpg", hero?.Backdrop);
    }

    [Fact]
    public async Task LibraryPageController_Hero_OfAnEmptyLibrary_IsEmpty()
    {
        LibraryPageController page = LibrariesPageSlotTests.EmptyLibraryIn(Screen.Tv);

        Assert.Null(await page.Hero(LibrariesGoldenTests.FilmsId));
    }

    private static readonly Guid Stranger = Guid.Parse("00000000-0000-4000-8000-0000000000b2");

    private static readonly BudgetDatabase Activity = new(movies: 0, shows: 0, extra: context =>
    {
        context.ActivityLogs.AddRange(
            Logged(BudgetDatabase.Caller, "playback.stream_started", minutesAgo: 5),
            Logged(BudgetDatabase.Caller, "playback.stream_resumed", minutesAgo: 1),
            Logged(Stranger, "playback.stream_started", minutesAgo: 2),
            Logged(null, "encoder.queued", minutesAgo: 3)
        );
    });

    private static ActivityLog Logged(Guid? user, string type, int minutesAgo) =>
        new()
        {
            Category = user switch
            {
                null => ActivityCategory.Encoder,
                _ => ActivityCategory.Playback,
            },
            Type = type,
            Time = DateTime.UtcNow.AddMinutes(-minutesAgo),
            UserId = user,
        };

    private static MyActivityPageController ActivityPage(BudgetDatabase database)
    {
        Mock<IConfigurationStore> config = new();

        return new(
            new ActivityFeedReader(
                new ActivityQueries(database),
                new ActivityLogSettings(config.Object)
            )
        )
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };
    }

    [Fact]
    public async Task MyActivityPageController_Feed_HoldsOnlyTheRowsOfTheCaller_NewestFirst()
    {
        MyActivityPageController page = ActivityPage(Activity);

        List<NMActivityItem> feed = (await page.Feed()).ItemsOf<NMActivityItem>();

        Assert.Equal(
            ["playback.stream_resumed", "playback.stream_started"],
            feed.Select(item => item.Kind)
        );
        Assert.All(feed, item => Assert.True(item.Success));
    }

    [Fact]
    public async Task MyActivityPageController_Feed_OfACallerWhoDidNothing_IsEmpty()
    {
        MyActivityPageController page = ActivityPage(NoTitles);

        Assert.Empty((await page.Feed()).Items);
    }
}
