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

using Microsoft.AspNetCore.Mvc;
using NoMercy.Data.DTOs.Specials;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each genre, anime, people, collection and special page holds the rows of the endpoint it sits beside.</summary>
[Trait("Category", "Catalog")]
public class CatalogGridPageTests
{
    private static readonly BudgetDatabase Database = GridPageCatalog.Catalog;

    private static readonly TitleListQueries Lists = new(Database.Viewing());

    private static readonly Guid Caller = BudgetDatabase.Caller;

    [Fact]
    public async Task Genres_HoldsTheGenresOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        List<string> today =
        [
            .. (
                await new GenreRepository(context).GetGenresWithCountsAsync(Caller, "en", 1000, 0)
            ).Select(genre => genre.Id.ToString()),
        ];
        GenresPageController page = new(new GenreQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["28", "12"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task Genre_HoldsTheTitlesOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        (GenreDetailDto? _, List<HomeMovieCardDto> movies, List<HomeTvCardDto> shows) =
            await new GenreRepository(context).GetGenreCardsAsync(Caller, 28, "en", "US", 1000, 0);
        GenrePageController page = new(Lists) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid("28");

        Assert.Equal(["301", "2001"], Titles(movies, shows));
        Assert.Equal(Titles(movies, shows), GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task AnimeThemes_HoldsTheThemesOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        List<string> today =
        [
            .. (
                await new AnimeThemeRepository(context).GetThemesWithCountsAsync(
                    Caller,
                    "en",
                    1000,
                    0
                )
            ).Select(theme => theme.Id.ToString()),
        ];
        AnimeThemesPageController page = new(new AnimeGroupQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["2", "1"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task AnimeTheme_HoldsTheTitlesOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        (AnimeThemeDetailDto? _, List<HomeMovieCardDto> movies, List<HomeTvCardDto> shows) =
            await new AnimeThemeRepository(context).GetThemeCardsAsync(
                Caller,
                1,
                "en",
                "US",
                1000,
                0
            );
        AnimeThemePageController page = new(Lists) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid("1");

        Assert.Equal(["301", "2001"], Titles(movies, shows));
        Assert.Equal(Titles(movies, shows), GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task AnimeDemographics_HoldsTheGroupsOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        List<string> today =
        [
            .. (
                await new AnimeDemographicRepository(context).GetDemographicsWithCountsAsync(
                    Caller,
                    "en",
                    1000,
                    0
                )
            ).Select(group => group.Id.ToString()),
        ];
        AnimeDemographicsPageController page = new(new AnimeGroupQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["2", "1"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task AnimeDemographic_HoldsTheTitlesOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        (AnimeDemographicDetailDto? _, List<HomeMovieCardDto> movies, List<HomeTvCardDto> shows) =
            await new AnimeDemographicRepository(context).GetDemographicCardsAsync(
                Caller,
                2,
                "en",
                "US",
                1000,
                0
            );
        AnimeDemographicPageController page = new(Lists) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid("2");

        Assert.Equal(["2002"], Titles(movies, shows));
        Assert.Equal(Titles(movies, shows), GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task AnimeSeasons_HoldsTheSeasonsOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        List<string> today =
        [
            .. (
                await new AnimeSeasonRepository(context).GetSeasonsWithCountsAsync(Caller, 1000, 0)
            ).Select(season => season.Id.ToString()),
        ];
        AnimeSeasonsPageController page = new(new AnimeGroupQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["3", "2", "1"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task AnimeSeason_HoldsTheTitlesOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        (AnimeSeasonDetailDto? _, List<HomeMovieCardDto> movies, List<HomeTvCardDto> shows) =
            await new AnimeSeasonRepository(context).GetSeasonCardsAsync(
                Caller,
                3,
                "en",
                "US",
                1000,
                0
            );
        AnimeSeasonPageController page = new(Lists) { ControllerContext = Context() };

        NMGrid? grid = await page.Grid("3");

        Assert.Equal(["2001"], Titles(movies, shows));
        Assert.Equal(Titles(movies, shows), GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task People_HoldsThePeopleOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        List<string> today =
        [
            .. (await new PeopleRepository(context).GetPeopleAsync(Caller, "en", 1000, 0)).Select(
                person => person.Id.ToString()
            ),
        ];
        PeoplePageController page = new(new PeopleQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["7002", "7001"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task Collection_HoldsThePartsOfTodaysEndpoint()
    {
        Collection? collection = await new CollectionRepository(Database).GetCollectionAsync(
            Caller,
            601,
            "en",
            "US"
        );
        List<string> today =
        [
            .. collection!
                .CollectionMovies.Select(part => part.Movie)
                .OrderBy(movie => movie.ReleaseDate)
                .Select(movie => movie.Id.ToString()),
        ];
        CollectionPageController page = new(Lists, new CollectionInfoQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid("601");

        Assert.Equal(["302", "301"], today);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    [Fact]
    public async Task Special_HoldsTheItemsOfTodaysEndpoint()
    {
        using MediaContext context = Database.CreateDbContext();
        SpecialRepository repository = new(context, Database);
        SpecialDetailDto? detail = await repository.GetSpecialDetailAsync(
            Caller,
            GridPageCatalog.SpecialId
        );
        SpecialItemProjections items = await repository.GetSpecialItemProjectionsAsync(
            Caller,
            detail!.Items.Where(item => item.MovieId.HasValue).Select(item => item.MovieId!.Value),
            detail.Items.Where(item => item.EpisodeId.HasValue).Select(item => item.TvId),
            "US"
        );
        List<string> today =
        [
            .. items.Movies.Select(movie => movie.Id.ToString()),
            .. items.Tvs.Select(show => show.Id.ToString()),
        ];
        SpecialPageController page = new(Lists, new OverviewQueries(Database.Viewing()))
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid(GridPageCatalog.SpecialId.ToString());

        Assert.Equal(3, today.Count);
        Assert.Equal(today, GridPageDatabases.Ids(grid));
    }

    // The endpoint merges movies and shows by title, a movie first on a tie.
    private static List<string> Titles(List<HomeMovieCardDto> movies, List<HomeTvCardDto> shows) =>
        [
            .. movies
                .Select(movie => (movie.TitleSort, Kind: 0, movie.Id))
                .Concat(shows.Select(show => (show.TitleSort, Kind: 1, show.Id)))
                .OrderBy(card => card.TitleSort, StringComparer.Ordinal)
                .ThenBy(card => card.Kind)
                .Select(card => card.Id.ToString()),
        ];

    private static ControllerContext Context() => PageDatabases.ContextFor(Screen.Desktop);
}
