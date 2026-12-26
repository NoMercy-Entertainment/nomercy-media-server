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

using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A page brings its words in the viewer's language: its own, and those its parts show by themselves.</summary>
[Trait("Category", "Home")]
public class PageWordsTests
{
    private static async Task<IReadOnlyDictionary<string, string>> WordsOf(PageController page)
    {
        PageAnswer answer = await page.WholePage();

        return answer.Words!.Texts;
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Desktop)]
    [InlineData(Screen.Tv)]
    public async Task Home_InDutch_BringsItsWords(Screen screen)
    {
        IReadOnlyDictionary<string, string> words = await WordsOf(
            HomePageSlotTests.PageFor(screen, language: "nl")
        );

        Assert.Equal("Doorgaan met kijken", words["home.continue_watching"]);
        Assert.Equal("Nieuw in {library}", words["library.base.latest_in"]);
        Assert.Contains("components.carousel.next_slide", words.Keys);
    }

    [Fact]
    public async Task Home_OfAnEmptyServer_BringsTheWordsOfTheEmptyPage()
    {
        IReadOnlyDictionary<string, string> words = await WordsOf(
            HomePageSlotTests.PageFor(Screen.Phone, PageDatabases.NoLibraries, language: "nl")
        );

        Assert.Contains("home.empty.no_libraries", words.Keys);
        Assert.Contains("home.empty.ask_owner", words.Keys);
    }

    [Fact]
    public async Task Libraries_InDutch_BringsTheNamesOfTheSeasons()
    {
        IReadOnlyDictionary<string, string> words = await WordsOf(
            LibrariesPageAnimeTests.PageWithNoAnime(Screen.Phone, "nl")
        );

        Assert.Equal("Zomer {year}", words["library.season.summer"]);
        Assert.Contains("library.base.item_count", words.Keys);
    }
}
