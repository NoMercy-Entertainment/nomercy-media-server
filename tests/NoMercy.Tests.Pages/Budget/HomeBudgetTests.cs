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

using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Home;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Budget;

/// <summary>The latest-in-library rows of the Rune home page run one query that reads only the rows and columns its cards draw.</summary>
[Trait("Category", "Budget")]
public sealed class HomeBudgetTests : IDisposable
{
    private readonly BudgetDatabase _database = new();

    private HomePageController Page() =>
        new(
            new LibraryQueries(_database.Viewing()),
            new GenreQueries(_database.Viewing()),
            new ContinueQueries(_database.Viewing()),
            new TitleQueries(_database.Viewing())
        )
        {
            ControllerContext = LibrariesPageSlotTests.ContextFor(Screen.Desktop),
        };

    [Fact]
    public async Task LatestInLibraries_OnADesktop_IsOneQueryPerLibraryAndKindWithinBudget()
    {
        HomePageController page = Page();
        // The genre rows are the home card's load, shared by the whole request; not counted here.
        await page.HomeCard();
        _database.Budget.Clear();

        List<NMCarousel> rows = [.. await page.LatestInLibraries()];

        Assert.Equal(5, rows.Sum(row => row.Items.Count));
        _database.Budget.AssertKeyedWithin(
            LibrariesOverviewBudgetTests.LibraryColumns,
            LibrariesOverviewBudgetTests.PlacedCardColumns,
            5,
            cardQueries: 4
        );
    }

    public void Dispose() => _database.Dispose();
}
