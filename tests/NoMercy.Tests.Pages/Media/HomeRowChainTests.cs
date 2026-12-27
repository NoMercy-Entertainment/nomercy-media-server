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
using NoMercy.Pages.Media.Home;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The home's rows carry the skip links of today's home, and name only rows the page has.</summary>
[Trait("Category", "Unit")]
public sealed class HomeRowChainTests
{
    [Fact]
    public async Task The_rows_form_a_circle_through_the_continue_row()
    {
        HomePageController page = HomePageSlotTests.PageFor(
            Screen.Desktop,
            PageDatabases.Liker
        );

        NMCarousel first = await page.ContinueWatching();
        List<NMCarousel> rows =
        [
            .. await page.LatestInLibraries(),
            .. await page.Genres(),
        ];

        // A row's own id is set when the page is written, so the links are checked by the names.
        Assert.StartsWith("library_", first.NextId);
        Assert.StartsWith("genre_", first.PreviousId);
        Assert.Equal("continue", rows[0].PreviousId);
        Assert.Equal("continue", rows[^1].NextId);
        Assert.StartsWith("genre_", rows[0].NextId);
        Assert.Equal(first.NextId, rows[1].PreviousId);
    }

    [Fact]
    public async Task An_empty_continue_row_is_not_named_by_the_others()
    {
        HomePageController page = HomePageSlotTests.PageFor(Screen.Desktop);

        List<NMCarousel> rows =
        [
            .. await page.LatestInLibraries(),
            .. await page.Genres(),
        ];

        Assert.Null(rows[0].PreviousId);
        Assert.Null(rows[^1].NextId);
    }

    // Today's phone home asks for the lolomo layout, which has no library rows.
    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public async Task A_phone_and_a_tablet_link_genre_rows_only(Screen screen)
    {
        HomePageController page = HomePageSlotTests.PageFor(screen, PageDatabases.Liker);

        NMCarousel first = await page.ContinueWatching();

        Assert.StartsWith("genre_", first.NextId);
        Assert.StartsWith("genre_", first.PreviousId);
    }
}
