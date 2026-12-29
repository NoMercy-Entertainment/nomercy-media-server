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

using NoMercy.Pages.Media.Activity;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>Every page of the media area (home, libraries, grids, lists, search, watch) answers its whole page from seeded data.</summary>
[Collection(SeededTests.Name)]
[Trait("Category", "Unit")]
public sealed class MediaDataTests
{
    private static readonly BudgetDatabase Catalog = GridPageCatalog.Catalog;
    private static readonly BudgetDatabase Lists = MediaPageCatalog.Catalog;

    internal static readonly GoldenCase[] Cases =
    [
        GoldenPages.Of<NoMercy.Pages.Media.Home.HomePageController>("media", PageDatabases.Home),
        GoldenPages.Of<NoMercy.Pages.Media.Home.HomePageController>(
            "media",
            PageDatabases.Home,
            Screen.Tv
        ),
        GoldenPages.Of<NoMercy.Pages.Media.Libraries.LibrariesPageController>(
            "media",
            PageDatabases.Libraries
        ),
        GoldenPages.Of<LibraryPageController>(
            "media",
            PageDatabases.Libraries,
            arguments: ("libraryId", BudgetDatabase.FilmsId)
        ),
        GoldenPages.Of<LibraryLetterPageController>(
            "media",
            PageDatabases.Libraries,
            arguments: [("libraryId", BudgetDatabase.FilmsId), ("letter", "A")]
        ),
        GoldenPages.Of<MyActivityPageController>("media", GoldenDatabases.Dashboard),
        GoldenPages.Of<WatchPageController>(
            "media",
            InfoBaselineCatalog.Catalog,
            arguments: [("type", "movie"), ("id", InfoBaselineCatalog.FullFilmId.ToString())]
        ),
        GoldenPages.Of<NoMercy.Pages.Media.Grids.GenresPageController>("media", Catalog),
        GoldenPages.Of<NoMercy.Pages.Media.Grids.GenrePageController>(
            "media",
            Catalog,
            arguments: ("id", "28")
        ),
        GoldenPages.Of<PeoplePageController>("media", Catalog),
        GoldenPages.Of<AnimeThemesPageController>("media", Catalog),
        GoldenPages.Of<AnimeThemePageController>("media", Catalog, arguments: ("id", "1")),
        GoldenPages.Of<AnimeDemographicsPageController>("media", Catalog),
        GoldenPages.Of<AnimeDemographicPageController>("media", Catalog, arguments: ("id", "1")),
        GoldenPages.Of<AnimeSeasonsPageController>("media", Catalog),
        GoldenPages.Of<AnimeSeasonsPageController>("media", Catalog, Screen.Tv),
        GoldenPages.Of<AnimeSeasonPageController>("media", Catalog, arguments: ("id", "1")),
        GoldenPages.Of<CollectionsPageController>("media", Catalog),
        GoldenPages.Of<CollectionsPageController>("media", Catalog, Screen.Tv),
        .. OnEachScreen<CollectionPageController>("601"),
        GoldenPages.Of<NoMercy.Pages.Media.Grids.SpecialsPageController>("media", Catalog),
        .. OnEachScreen<SpecialPageController>(GridPageCatalog.SpecialId.ToString()),
        GoldenPages.Of<FavoritesPageController>("media", Catalog),
        GoldenPages.Of<ListsPageController>("media", Lists),
        GoldenPages.Of<ListsPageController>("media", Lists, Screen.Tv),
        GoldenPages.Of<ListPageController>(
            "media",
            Lists,
            arguments: ("id", MediaPageCatalog.ListId.ToString())
        ),
        GoldenPages.Of<ListPageController>(
            "media",
            Lists,
            ("id", MediaPageCatalog.ListId.ToString()),
            Screen.Tv
        ),
        GoldenPages.Of<MyListPageController>("media", Lists),
        GoldenPages.Of<SearchPageController>("media", Catalog, arguments: ("id", "Alpha")),
        GoldenPages.Of<RecommendedMoviesPageController>("media", Catalog),
        GoldenPages.Of<RecommendedTvPageController>("media", Catalog),
        GoldenPages.Of<RecommendedAnimePageController>("media", Catalog),
        GoldenPages.Of<PhysicalMediaPageController>("media", Catalog),
    ];

    // The page of a set of titles differs per screen: a TV draws its hero in two slots.
    private static IEnumerable<GoldenCase> OnEachScreen<TPage>(string id)
        where TPage : PageController =>
        new[] { Screen.Desktop, Screen.Phone, Screen.Tv }.Select(screen =>
            GoldenPages.Of<TPage>("media", Catalog, ("id", id), screen)
        );

    public static TheoryData<string> Names() => [.. Cases.Select(golden => golden.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_media_page_answers_its_golden(string name) =>
        await GoldenAssert.Answers(Cases.Single(golden => golden.Name == name));
}
