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
using System.Text.RegularExpressions;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Texts;

/// <summary>No page can send a word the server has no text for: no client has a file to fall back on.</summary>
[Trait("Category", "Words")]
public partial class PageTextsTests
{
    private const string Dutch = "nl";

    private static readonly PageTexts Lists = new();

    // "home.continue_watching", never the sentence "Continue watching".
    [GeneratedRegex(
        @"^[a-z][\w-]*(\.[\w*-]+)+$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ProperKey();

    private static IEnumerable<string> KeysOfEveryPage() =>
        typeof(PageTexts)
            .Assembly.GetCustomAttributes<PageWordTableAttribute>()
            .SelectMany(entry =>
                (IReadOnlyList<string>)
                    entry.Table.GetProperty(nameof(IPageWords.PageWords))!.GetValue(null)!
            )
            .Concat(AppWords.Everywhere)
            .Concat(KeysOfTheMenus())
            .Distinct()
            .Order(StringComparer.Ordinal);

    // An owner with every kind of library, a disc drive and shared encoding has every menu entry.
    private static IEnumerable<string> KeysOfTheMenus()
    {
        FrameFacts everything = new(
            FrameViewer.Owner,
            OpticalAccess: true,
            [
                new("01JZ0000000000000000000001", "Films", "movie", 1),
                new("01JZ0000000000000000000002", "Songs", "music", 2),
            ],
            HasAnime: true,
            HasPlayableDisc: true,
            HasDiscDrive: true,
            DistributedEncoding: true,
            PluginEntries: []
        );

        return AppFrame
            .Build(everything, [], Screen.Desktop)
            .Sections.SelectMany(section =>
                section.Entries.Select(entry => entry.Title).Append(section.Title)
            )
            .OfType<Text>()
            .Where(title => title.Translate)
            .Select(title => title.Key);
    }

    [Fact]
    public void Pages_HaveWords() => Assert.True(KeysOfEveryPage().Count() > 100);

    [Fact]
    public void EveryKeyOfEveryPage_IsAProperKey() =>
        Assert.DoesNotContain(KeysOfEveryPage(), key => !ProperKey().IsMatch(key));

    [Theory]
    [InlineData(PageTexts.Fallback)]
    [InlineData(Dutch)]
    public void EveryKeyOfEveryPage_HasAText(string language) =>
        Assert.DoesNotContain(KeysOfEveryPage(), key => Lists.TextsOf(key, language).Count == 0);

    [Fact]
    public void EveryLanguage_HasTheSameProperKeys()
    {
        IEnumerable<string> english = PageTexts.KeysOf(PageTexts.Fallback).Order();

        Assert.All(english, key => Assert.Matches(ProperKey(), key));
        Assert.All(PageTexts.Languages, language =>
            Assert.Equal(english, PageTexts.KeysOf(language).Order())
        );
    }

    [Fact]
    public void ALanguageWithoutAList_GetsEnglish() =>
        Assert.Equal("Known credits", Lists.TextOf("person.known_credits", "xx"));

    [Fact]
    public void ACountedWord_GivesEveryForm() =>
        Assert.Equal(
            ["music.track_count_one", "music.track_count_other"],
            Lists.TextsOf("music.track_count", Dutch).Keys.Order()
        );

    [Fact]
    public void AFamily_GivesEveryWordBelowIt() =>
        Assert.Contains("time.minutes", Lists.TextsOf("time.*", Dutch).Keys);

    [Fact]
    public void NoText_HasAHoleTheClientsDoNotFill() =>
        Assert.DoesNotContain(
            PageTexts.Languages.SelectMany(language =>
                KeysOfEveryPage().SelectMany(key => Lists.TextsOf(key, language).Values)
            ),
            text => text.Contains("{{", StringComparison.Ordinal)
        );
}
