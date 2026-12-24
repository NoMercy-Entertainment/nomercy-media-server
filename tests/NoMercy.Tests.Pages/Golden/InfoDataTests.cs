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

using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>The info page of a movie and of a show, and the page of a person, answer their whole page from seeded data.</summary>
[Collection(SeededTests.Name)]
[Trait("Category", "Unit")]
public sealed class InfoDataTests
{
    internal static readonly GoldenCase[] Cases =
    [
        GoldenPages.Of<InfoPageController>(
            "info",
            InfoBaselineCatalog.Catalog,
            variant: "movie",
            arguments:
            [
                ("kind", "movie"),
                ("id", InfoBaselineCatalog.FullFilmId.ToString()),
            ]
        ),
        GoldenPages.Of<InfoPageController>(
            "info",
            InfoBaselineCatalog.Catalog,
            Screen.Tv,
            variant: "movie",
            arguments:
            [
                ("kind", "movie"),
                ("id", InfoBaselineCatalog.FullFilmId.ToString()),
            ]
        ),
        GoldenPages.Of<InfoPageController>(
            "info",
            InfoBaselineCatalog.Catalog,
            variant: "tv",
            arguments:
            [
                ("kind", "tv"),
                ("id", InfoBaselineCatalog.ShowId.ToString()),
            ]
        ),
        GoldenPages.Of<MissingEpisodesPageController>(
            "info",
            MissingEpisodesPageTests.Source,
            arguments: ("id", MissingEpisodesPageTests.ShowId.ToString())
        ),
        Person(Screen.Desktop),
        Person(Screen.Tv),
    ];

    private static GoldenCase Person(Screen screen) =>
        GoldenPages.Of<PersonPageController>(
            "info",
            MediaPageCatalog.Catalog,
            screen,
            services: NoTmdb.Services,
            arguments: ("id", MediaPageCatalog.PersonId.ToString())
        );

    public static TheoryData<string> Names() => [.. Cases.Select(golden => golden.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_info_page_answers_its_golden(string name) =>
        await GoldenAssert.Answers(Cases.Single(golden => golden.Name == name));
}
