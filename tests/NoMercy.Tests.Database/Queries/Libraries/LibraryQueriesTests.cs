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

using FluentAssertions;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Libraries;

[Trait("Category", "Budget")]
public sealed class LibraryQueriesTests : IDisposable
{
    private static readonly string[] CardColumns =
    [
        "Kind", "Id", "Title", "TitleSort", "Overview", "Poster", "Backdrop", "Logo",
        "ColorPalette", "HaveItems", "NumberOfItems",
    ];

    private readonly BudgetDatabase _database = new();
    private readonly LibraryQueries _queries;

    public LibraryQueriesTests() => _queries = new(_database);

    [Fact]
    public async Task Titles_FirstPart_IsOneQueryWithinBudget()
    {
        List<TitleCardRow> part = await _queries.Titles(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            10,
            TitleCursor.Start,
            CancellationToken.None
        );

        part.Should().HaveCount(5);
        _database.Budget.AssertWithin(CardColumns, 5);
    }

    [Fact]
    public async Task Titles_ForAUserOutsideTheLibrary_IsEmpty()
    {
        List<TitleCardRow> part = await _queries.Titles(
            Guid.NewGuid(),
            BudgetDatabase.FilmsId,
            10,
            TitleCursor.Start,
            CancellationToken.None
        );

        part.Should().BeEmpty();
    }

    [Fact]
    public async Task Titles_AfterTheCursorOfAFullPart_ReturnsTheRest()
    {
        List<TitleCardRow> first = await _queries.Titles(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            2,
            TitleCursor.Start,
            CancellationToken.None
        );
        List<TitleCardRow> second = await _queries.Titles(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            10,
            TitleCursor.FromMark(TitleCursor.MarkAfter(first, 2)),
            CancellationToken.None
        );

        first.Select(row => row.Id).Should().Equal(1001, 1002);
        second.Select(row => row.Id).Should().Equal(1003, 2001, 2002);
    }

    [Fact]
    public async Task LetterTitles_ForOneLetter_ReturnsOnlyTitlesStartingWithIt()
    {
        List<TitleCardRow> part = await _queries.LetterTitles(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            "F",
            null,
            10,
            TitleCursor.Start,
            CancellationToken.None
        );

        part.Select(row => row.Id).Should().Equal(1001, 1002, 1003);
        _database.Budget.AssertWithin(CardColumns, 3);
    }

    [Fact]
    public async Task Libraries_ForTheCaller_ListsOnlyVisibleLibrariesInOwnerOrder()
    {
        List<LibraryRow> libraries = await _queries.Libraries(
            BudgetDatabase.Caller,
            CancellationToken.None
        );

        libraries.Select(library => library.Id).Should().Equal(BudgetDatabase.FilmsId, BudgetDatabase.SongsId);
    }

    [Fact]
    public async Task NewestPerLibrary_WithACountOfOne_ReturnsOneTitleOfEachKindOfTheLibrary()
    {
        List<TitleCardRow> rows = await _queries.NewestPerLibrary(
            BudgetDatabase.Caller,
            1,
            CancellationToken.None
        );

        rows.Select(row => row.Kind).Should().BeEquivalentTo(["movie", "tv"]);
        rows.Should().OnlyContain(row => row.LibraryId == BudgetDatabase.FilmsId);
    }

    public void Dispose() => _database.Dispose();
}
