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
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Paging;

public sealed class TitleCursorTests
{
    private static TitleCardRow Row(int id) =>
        new()
        {
            Kind = "movie",
            Id = id,
            Title = $"Film {id}",
            TitleSort = $"film {id}",
            HaveItems = 1,
            NumberOfItems = 1,
        };

    [Fact]
    public void FromMark_OfAMadeMark_ReturnsTheSameCursor()
    {
        TitleCursor cursor = new("film 7", "movie", 7);

        TitleCursor.FromMark(cursor.ToMark()).Should().Be(cursor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("300")]
    [InlineData("not a mark!")]
    public void FromMark_OfNoMarkOrAForeignOne_IsTheStart(string? mark)
    {
        TitleCursor.FromMark(mark).Should().Be(TitleCursor.Start);
    }

    [Fact]
    public void MarkAfter_OfAPartThatIsNotFull_IsNull()
    {
        TitleCursor.MarkAfter([Row(1)], 2).Should().BeNull();
    }

    [Fact]
    public void MarkAfter_OfAFullPart_IsTheMarkOfItsLastRow()
    {
        string? mark = TitleCursor.MarkAfter([Row(1), Row(2)], 2);

        TitleCursor.FromMark(mark).Should().Be(TitleCursor.Of(Row(2)));
    }
}
