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

using System.Reflection;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The pages that show a video list or the watch list update when it changes.</summary>
[Trait("Category", "MediaPages")]
public class VideoListAndWatchListRuleTests
{
    private static List<string> ChangesOf(Type page, string slot) =>
        [
            .. page.GetMethod(slot)!
                .GetCustomAttributes()
                .OfType<IUpdateRule>()
                .Where(rule => rule.Rule.When == "changed")
                .Select(rule => rule.Rule.Data!),
        ];

    [Theory]
    [InlineData(typeof(ListsPageController), "Grid", "VideoList")]
    [InlineData(typeof(ListsPageController), "NothingToShow", "VideoList")]
    [InlineData(typeof(ListPageController), "Grid", "VideoList")]
    [InlineData(typeof(ListPageController), "NothingToShow", "VideoList")]
    [InlineData(typeof(MyListPageController), "Grid", "WatchList")]
    [InlineData(typeof(MyListPageController), "NothingToShow", "WatchList")]
    [InlineData(typeof(InfoPageController), "InfoHero", "WatchList")]
    [InlineData(typeof(CollectionPageController), "InfoHero", "WatchList")]
    [InlineData(typeof(SpecialPageController), "InfoHero", "WatchList")]
    public void ASlot_UpdatesOnTheChangeOfTheListItShows(Type page, string slot, string change)
    {
        Assert.Contains(change, ChangesOf(page, slot));
    }
}
