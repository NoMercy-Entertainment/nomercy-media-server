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

using NoMercy.Database;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The my list page holds the movies and shows of the stored watch list that the user may see.</summary>
[Trait("Category", "MediaPages")]
public class MyListPageTests
{
    private static readonly BudgetDatabase Database = GridPageDatabases.Titles;

    private static MyListPageController Page() =>
        new(new WatchListQueries(Database.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    [Fact]
    public async Task Grid_HoldsTheWatchListRowsOfTheCallerInAVisibleLibrary()
    {
        using MediaContext context = Database.CreateDbContext();
        List<string> stored =
        [
            .. context
                .WatchListItems.Where(item => item.UserId == BudgetDatabase.Caller)
                .Where(item =>
                    item.MovieId != null && item.Movie!.LibraryId == BudgetDatabase.FilmsId
                )
                .Select(item => item.MovieId!.Value.ToString())
                .AsEnumerable()
                .Order(),
        ];

        List<string> shown = [.. GridPageDatabases.Ids(await Page().Grid()).Order()];

        Assert.Equal(["301", "302"], stored);
        Assert.Equal(stored, shown);
    }

    [Fact]
    public async Task NothingToShow_IsNullWhileTheListHoldsTitles()
    {
        Assert.Null(await Page().NothingToShow());
    }
}
