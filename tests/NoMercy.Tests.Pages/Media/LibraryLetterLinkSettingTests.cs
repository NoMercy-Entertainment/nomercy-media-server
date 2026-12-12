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

using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Configuration;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A library row links to its letter pages once it holds more titles than the titles-per-page setting.</summary>
[Trait("Category", "Libraries")]
public sealed class LibraryLetterLinkSettingTests : IDisposable
{
    private const string Films = "01JZ0000000000000000000001";

    private static readonly BudgetDatabase TwoHundredFilms = new(movies: 200, shows: 0);

    private readonly int _original = RuntimeServerSettings.Current.TitlesPerPage;

    public void Dispose() => RuntimeServerSettings.Current.TitlesPerPage = _original;

    [Theory]
    [InlineData(100, "/libraries/" + Films + "/letter/A")]
    [InlineData(300, "/libraries/" + Films)]
    public async Task Libraries_OnAPhone_LinksToLettersOnlyBeyondTheSetting(
        int titlesPerPage,
        string expected
    )
    {
        RuntimeServerSettings.Current.TitlesPerPage = titlesPerPage;

        IEnumerable<NMCarousel> rows = await LibrariesPageSlotTests
            .Overview(Screen.Phone, TwoHundredFilms)
            .Libraries();

        Assert.Equal(expected, rows.Single(row => row.Title?.Key == "Films").MoreLink);
    }

    [Theory]
    [InlineData(100, "/libraries/" + Films + "/letter/A")]
    [InlineData(300, "/libraries/" + Films)]
    public async Task LatestInLibraries_OnADesktop_LinksToLettersOnlyBeyondTheSetting(
        int titlesPerPage,
        string expected
    )
    {
        RuntimeServerSettings.Current.TitlesPerPage = titlesPerPage;

        IEnumerable<NMCarousel> rows = await HomePageSlotTests
            .PageFor(Screen.Desktop, over: TwoHundredFilms)
            .LatestInLibraries();

        Assert.Equal(expected, Assert.Single(rows).MoreLink);
    }
}
