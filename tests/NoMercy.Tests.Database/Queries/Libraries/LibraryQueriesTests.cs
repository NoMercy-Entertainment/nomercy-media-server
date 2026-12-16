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
    private readonly LibraryQueries _queries;

    public LibraryQueriesTests() => _queries = new(_database.Viewing());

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
        Guid outsider = Guid.NewGuid();

        List<TitleCardRow> part = await new LibraryQueries(_database.Viewing(outsider)).Titles(
            outsider,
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
    public async Task Letters_OfALibrary_AreTheIndexLettersThatHoldATitle_InOneQuery()
    {
        List<string> letters = await _queries.Letters(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            CancellationToken.None
        );

        letters.Should().Equal("F", "S");
        _database.Budget.Commands.Should().HaveCount(1);
    }

    [Fact]
    public async Task Letters_ForAUserOutsideTheLibrary_AreNone()
    {
        Guid outsider = Guid.NewGuid();

        List<string> letters = await new LibraryQueries(_database.Viewing(outsider)).Letters(
            outsider,
            BudgetDatabase.FilmsId,
            CancellationToken.None
        );

        letters.Should().BeEmpty();
    }

    [Fact]
    public async Task Libraries_ForTheCaller_ListsOnlyVisibleLibrariesInOwnerOrder()
    {
        List<LibraryRow> libraries = await _queries.Libraries(
            BudgetDatabase.Caller,
            CancellationToken.None
        );

        libraries
            .Select(library => library.Id)
            .Should()
            .Equal(BudgetDatabase.FilmsId, BudgetDatabase.SongsId);
    }

    [Fact]
    public async Task NewestInLibrary_WithACountOfOne_ReturnsOneTitleOfEachKindOfTheLibrary()
    {
        List<TitleCardRow> rows = await _queries.NewestInLibrary(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            null,
            1,
            CancellationToken.None
        );

        rows.Select(row => row.Kind).Should().Equal("movie", "tv");
        rows.Should().OnlyContain(row => row.LibraryId == BudgetDatabase.FilmsId);
        rows.Should().OnlyContain(row => row.Added != null);
    }

    [Fact]
    public async Task NewestInLibrary_IsOneCompiledQueryPerKind_WithinBudget()
    {
        List<TitleCardRow> rows = await _queries.NewestInLibrary(
            BudgetDatabase.Caller,
            BudgetDatabase.FilmsId,
            "nl",
            10,
            CancellationToken.None
        );

        _database.Budget.Commands.Should().HaveCount(2);
        _database.Budget.Commands.Sum(command => command.RowsRead).Should().Be(rows.Count);
    }

    [Fact]
    public async Task NewestInLibrary_ForAUserOutsideTheLibrary_IsEmpty()
    {
        Guid outsider = Guid.NewGuid();

        List<TitleCardRow> rows = await new LibraryQueries(
            _database.Viewing(outsider)
        ).NewestInLibrary(outsider, BudgetDatabase.FilmsId, null, 10, CancellationToken.None);

        rows.Should().BeEmpty();
    }

    public void Dispose() => _database.Dispose();
}
