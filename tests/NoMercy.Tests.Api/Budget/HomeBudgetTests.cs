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

using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Kit.Own;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Api.Media;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Api.Budget;

/// <summary>The latest-in-library rows of the Rune home page run one query that reads only the rows and columns its cards draw.</summary>
[Trait("Category", "Budget")]
public sealed class HomeBudgetTests : IDisposable
{
    private readonly BudgetDatabase _database = new();

    private HomePageController Page()
    {
        ClientInfo client = LibrariesGoldenTests.Client(Screen.Desktop);
        MediaContext context = _database.CreateDbContext();

        return new(
            new HomeService(
                new HomeRepository(context, _database),
                new LibraryRepository(_database),
                _database,
                client
            ),
            new LibraryQueries(_database)
        )
        {
            ControllerContext = LibrariesPageSlotTests.ContextFor(Screen.Desktop),
        };
    }

    [Fact]
    public async Task LatestInLibraries_OnADesktop_IsOneQueryPerLibraryAndKindWithinBudget()
    {
        List<NMCarousel> rows = [.. await Page().LatestInLibraries()];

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
