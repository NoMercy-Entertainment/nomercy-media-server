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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.MediaProcessing.Shows;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The info and person heads and the episodes row hold what today's endpoints hold for the same data.</summary>
[Trait("Category", "MediaPages")]
public class TitleHeadPageTests
{
    private static readonly BudgetDatabase Source = TitleHeadCatalog.Catalog;

    private const string MovieKind = MediaTypes.MovieMediaType;
    private const string TvKind = MediaTypes.TvMediaType;

    private static InfoPageController InfoPage() =>
        new(
            new InfoPageProvider(
                new TitleInfoQueries(Source.Viewing()),
                new TitleQueries(Source.Viewing()),
                new TitleHeadQueries(Source.Viewing()),
                new SeasonEpisodeQueries(Source.Viewing())
            )
        )
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    private static async Task<InfoResponseItemDto> TodaysMovie()
    {
        Movie? movie = await new MovieRepository(
            Source,
            NullLogger<MovieRepository>.Instance
        ).GetMovieDetailAsync(BudgetDatabase.Caller, TitleHeadCatalog.FilmId, "en", "US");

        return new(movie!, "US");
    }

    private static async Task<InfoResponseItemDto> TodaysShow()
    {
        TvDetail? detail = await new TvShowRepository(
            Source,
            Mock.Of<IMediaTypeClassifier>()
        ).GetTvAsync(BudgetDatabase.Caller, TitleHeadCatalog.ShowId, "en", "US");

        return new(detail!.Tv, "US", detail.Similars, detail.Recommendations);
    }

    [Fact]
    public async Task InfoHero_ForAVisibleMovie_HoldsPosterTitleControlsAndInfo()
    {
        InfoResponseItemDto today = await TodaysMovie();

        NMInfoHero? hero = await InfoPage().InfoHero(MovieKind, TitleHeadCatalog.FilmId.ToString());

        Assert.IsType<NMCard>(hero!.Poster!.Props);
        Assert.Equal(today.Title, Assert.IsType<NMTitle>(hero.Title!.Props).Name);
        Assert.Equal(
            ["play", "share", "like", "watch-list"],
            hero.Actions!.Select(action => action.Id)
                .Where(id => id is "play" or "share" or "like" or "watch-list")
        );
        Assert.Equal(
            [
                "NMFacts",
                "NMOverview",
                .. Enumerable.Repeat("NMTags", 7),
                "NMCredit",
            ],
            hero.Info.Select(item => item.Component)
        );
    }

    [Fact]
    public async Task InfoHero_KeepsTheLikeAndWatchListStateOfTheViewer()
    {
        NMInfoHero? hero = await InfoPage().InfoHero(MovieKind, TitleHeadCatalog.FilmId.ToString());

        Assert.Equal(
            $"/movie/{TitleHeadCatalog.FilmId}/like",
            hero!.Actions!.Single(action => action.Id == "like").Action.Target?.ToString()
        );
        Assert.True(hero.Actions!.Single(action => action.Id == "like").IsOn);
        Assert.True(hero.Actions!.Single(action => action.Id == "watch-list").IsOn);
    }

    [Fact]
    public async Task InfoHero_ForAShow_HoldsTheTitleOfTodaysTvEndpoint()
    {
        InfoResponseItemDto today = await TodaysShow();

        NMInfoHero? hero = await InfoPage().InfoHero(TvKind, TitleHeadCatalog.ShowId.ToString());

        Assert.Equal(today.Title, Assert.IsType<NMTitle>(hero!.Title!.Props).Name);
    }

    [Fact]
    public async Task PersonHead_HoldsTheFactsOfTodaysPersonEndpoint()
    {
        Person? today = await new PeopleRepository(
            Source.CreateDbContext()
        ).GetPersonWithCreditsAsync(TitleHeadCatalog.PersonId);
        PersonPageController page = new(new PersonDetailQueries(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMPersonHead head = Assert.IsType<NMPersonHead>(
            await page.Head(TitleHeadCatalog.PersonId.ToString())
        );

        Assert.Equal(
            (today!.Name, today.Biography, today.PlaceOfBirth, today.Profile),
            (head.Name, head.Biography, head.PlaceOfBirth, head.Profile)
        );
        Assert.Equal(
            (today.BirthDay?.ToString("yyyy-MM-dd"), today.DeathDay?.ToString("yyyy-MM-dd")),
            (head.Birthday, head.Deathday)
        );
        Assert.Equal(today.ExternalIds?.ImdbId, head.ExternalIds?.ImdbId);
    }
}
