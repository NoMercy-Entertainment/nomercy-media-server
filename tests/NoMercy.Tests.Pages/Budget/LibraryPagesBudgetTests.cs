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

using Moq;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Budget;

/// <summary>Each slot of the Rune library pages runs one query that reads only the rows and columns its cards draw.</summary>
[Trait("Category", "Budget")]
public sealed class LibraryPagesBudgetTests : IDisposable
{
    // The values one kit card draws, and the keys that order and page it.
    internal static readonly string[] CardColumns =
    [
        "Kind",
        "Id",
        "Title",
        "TitleSort",
        "Overview",
        "Poster",
        "Backdrop",
        "Logo",
        "ColorPalette",
        "HaveItems",
        "NumberOfItems",
    ];

    private readonly BudgetDatabase _database = new();

    private LibraryPageController OneLibrary(Screen screen)
    {
        return new(
            new LibraryQueries(_database.Viewing()),
            new(Mock.Of<NoMercy.Events.IEventBus>()),
            new LibrariesPageSlotTests.TwoLibraries()
        )
        {
            ControllerContext = LibrariesPageSlotTests.ContextFor(screen),
        };
    }

    [Fact]
    public async Task LetterGrid_IsOneQueryWithinBudget()
    {
        LibraryLetterPageController page = new(
            new LibraryQueries(_database.Viewing()),
            new LibrariesPageSlotTests.TwoLibraries()
        )
        {
            ControllerContext = LibrariesPageSlotTests.ContextFor(Screen.Phone),
        };

        NMGrid? grid = await page.Grid(BudgetDatabase.FilmsId, "F");

        Assert.Equal(3, grid?.Items.Count);
        _database.Budget.AssertWithin(CardColumns, grid!.Items.Count);
    }

    [Fact]
    public async Task Grid_FirstPart_IsOneQueryWithinBudget()
    {
        NMGrid? grid = await OneLibrary(Screen.Desktop).Grid(BudgetDatabase.FilmsId);

        Assert.Equal(5, grid?.Items.Count);
        _database.Budget.AssertWithin(CardColumns, grid!.Items.Count);
    }

    [Fact]
    public async Task Letters_OnATv_IsOneQueryWithinBudget()
    {
        List<NMCarousel> rows = [.. await OneLibrary(Screen.Tv).Letters(BudgetDatabase.FilmsId)];

        Assert.Equal(["F", "S"], rows.Select(row => row.Title?.Key));
        _database.Budget.AssertWithin(CardColumns, rows.Sum(row => row.Items.Count));
    }

    public void Dispose() => _database.Dispose();
}
