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

using I18N.DotNet;
using NoMercy.Api.Components;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>
/// No page lists its words: the engine finds them. Its "translations" answer must be the answer
/// each page gave from its hand-written list, which is kept here as the proof.
/// </summary>
[Trait("Category", "Home")]
public class PageWordsTests
{
    private static readonly string[] HomeWords =
    [
        "No libraries yet",
        "Create your first library to get started.",
        "Ask the server owner to add a library.",
        "Scanning your libraries",
        "Content will appear as it's found. This usually takes a few minutes.",
        "Your music is in Music",
        "This server has music libraries only. Open Music to start listening.",
        "Add library",
        "Open Music",
        "Continue watching",
        "library.base.remove_from_continue_watching",
        "library.base.remove_from_continue_watching_confirm",
        "library.base.latest_in",
        "See all",
        "Show All",
        "Toggle seen",
        "components.buttons.favorite",
    ];

    private static readonly string[] LibrariesWords =
    [
        "Favorites",
        "My Lists",
        "Collections",
        "Specials",
        "See all",
        "Show All",
        "Anime Themes",
        "Anime Demographics",
        "Anime Seasons",
        "{count} items",
        "Winter {year}",
        "Spring {year}",
        "Summer {year}",
        "Fall {year}",
    ];

    private static readonly string[] LibraryWords =
    [
        "Scanning your libraries",
        "Content will appear as it's found. This usually takes a few minutes.",
        "This library is empty",
        "Add media to the library folders and it will appear here.",
    ];

    // The words a row of the kit can show. The one-library page now has them too: its TV rows are kit rows.
    private static readonly string[] RowWords = ["See all", "Show All"];

    internal static void Speak(string language)
    {
        Localizer localizer = new();
        localizer.LoadXML(typeof(ServerTexts).Assembly, "Resources.I18N.xml", language);
        LocalizationHelper.UseForCurrentRequest(localizer);
    }

    // The answer a page gave from its own list, before the engine found the words.
    // A word whose Dutch text is its key was not sent, and is not sent now.
    private static IReadOnlyDictionary<string, string> ByHand(string[] words) =>
        words
            .Select(key => (key, text: LocalizationHelper.CurrentLocalizer.Localize(key)))
            .Where(word => word.text != word.key)
            .ToDictionary(word => word.key, word => word.text);

    private static void Same(
        IReadOnlyDictionary<string, string> expected,
        IReadOnlyDictionary<string, string> actual
    ) =>
        Assert.Equal(
            expected.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            actual.OrderBy(pair => pair.Key, StringComparer.Ordinal)
        );

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Desktop)]
    [InlineData(Screen.Tv)]
    public async Task Home_InDutch_IsTheAnswerOfTheHandWrittenList(Screen screen)
    {
        Speak("nl");
        PageController page = HomePageSlotTests.PageFor(screen, language: "nl");

        Translations answer = await page.Translations();

        Assert.Equal("nl", answer.Language);
        Assert.Equal("Doorgaan met kijken", answer.Texts["Continue watching"]);
        Assert.Equal("Nieuw in {library}", answer.Texts["library.base.latest_in"]);
        Same(ByHand(HomeWords), answer.Texts);
    }

    [Fact]
    public async Task Home_OfAnEmptyServer_HasTheSameWords()
    {
        Speak("nl");
        PageController page = HomePageSlotTests.PageFor(
            Screen.Phone,
            PageDatabases.NoLibraries,
            language: "nl"
        );

        Same(ByHand(HomeWords), (await page.Translations()).Texts);
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tv)]
    public async Task Libraries_InDutch_IsTheAnswerOfTheHandWrittenList(Screen screen)
    {
        Speak("nl");
        PageController page = LibrariesPageAnimeTests.PageWithNoAnime(screen, "nl");

        Same(ByHand(LibrariesWords), (await page.Translations()).Texts);
    }

    [Fact]
    public async Task Library_InDutch_IsTheHandWrittenListAndTheWordsOfAKitRow()
    {
        Speak("nl");
        PageController page = LibrariesPageSlotTests.OneLibraryIn(Screen.Phone, "nl");

        Same(
            ByHand([
                .. LibraryWords,
                .. RowWords,
            ]),
            (await page.Translations()).Texts
        );
    }

    [Fact]
    public async Task English_AnswersOnlyTheKeysTheServerOwns_WithTheirPhrase()
    {
        Speak("en");
        PageController page = HomePageSlotTests.PageFor(Screen.Phone);

        Translations answer = await page.Translations();

        Assert.Equal("en", answer.Language);
        Assert.Equal(
            [
                new KeyValuePair<string, string>("library.base.latest_in", "Latest in {library}"),
                new KeyValuePair<string, string>(
                    "library.base.remove_from_continue_watching",
                    "Remove from continue watching"
                ),
                new KeyValuePair<string, string>(
                    "library.base.remove_from_continue_watching_confirm",
                    "Are you sure you want to remove this from continue watching?"
                ),
            ],
            answer.Texts
        );
    }
}
