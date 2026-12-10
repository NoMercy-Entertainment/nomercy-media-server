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

using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Budget;

/// <summary>The library rows of the Rune libraries page run one query that reads only the rows and columns its cards draw.</summary>
[Trait("Category", "Budget")]
public sealed class LibrariesOverviewBudgetTests : IDisposable
{
    // The libraries are the key query; the cards are placed by library and newest first.
    internal static readonly string[] LibraryColumns = ["Id", "Title", "Type", "Titles"];
    internal static readonly string[] PlacedCardColumns =
    [
        .. LibraryPagesBudgetTests.CardColumns,
        "LibraryId",
        "Added",
    ];

    private readonly BudgetDatabase _database = new();

    private LibrariesPageController Page(Screen screen) =>
        LibrariesPageSlotTests.Overview(screen, _database);

    [Fact]
    // One compiled query per library and kind: the desktop leaves the music library out.
    public async Task Libraries_OnADesktop_IsOneQueryPerLibraryAndKindWithinBudget()
    {
        List<NMCarousel> rows = [.. await Page(Screen.Desktop).Libraries()];

        Assert.Equal(5, rows.Sum(row => row.Items.Count));
        _database.Budget.AssertKeyedWithin(LibraryColumns, PlacedCardColumns, 5, cardQueries: 2);
    }

    [Fact]
    public async Task Libraries_OnATv_IsOneQueryPerLibraryAndKindWithinBudget()
    {
        List<NMCarousel> rows = [.. await Page(Screen.Tv).Libraries()];

        Assert.Equal(5, rows.Sum(row => row.Items.Count));
        _database.Budget.AssertKeyedWithin(LibraryColumns, PlacedCardColumns, 5, cardQueries: 4);
    }

    public void Dispose() => _database.Dispose();
}
