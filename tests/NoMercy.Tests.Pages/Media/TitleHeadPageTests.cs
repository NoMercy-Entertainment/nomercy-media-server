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

using NoMercy.Api.DTOs.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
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

    private static InfoPageController InfoPage() => InfoPages.On(Source);

    private static async Task<InfoResponseItemDto> TodaysMovie()
    {
        Movie? movie = await new MovieQueries(Source).GetMovieDetailAsync(
            BudgetDatabase.Caller,
            TitleHeadCatalog.FilmId,
            "en",
            "US"
        );

        return new(movie!, "US");
    }

    private static async Task<InfoResponseItemDto> TodaysShow()
    {
        TvDetail? detail = await new TvShowQueries(Source).GetTvAsync(
            BudgetDatabase.Caller,
            TitleHeadCatalog.ShowId,
            "en",
            "US"
        );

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
            ["play", "share", "like", "manage"],
            hero.Actions!.Select(action => action.Id)
                .Where(id => id is "play" or "share" or "like" or "manage")
        );
        Assert.Equal(
            [
                "NMFacts",
                "NMOverview",
                .. Enumerable.Repeat("NMTags", 6),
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
        Assert.Equal(
            "components.buttons.remove_from_watchlist",
            hero.Actions!.Single(action => action.Id == "manage")
                .Action.Items!.Single(item => item.Id == "watch-list")
                .Title!.Key
        );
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
        Person? today = await new PersonQueries(Source).GetPersonWithCreditsAsync(
            TitleHeadCatalog.PersonId
        );
        PersonPageController page = new(NoTmdb.PersonPage(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMInfoHero head = Assert.IsType<NMInfoHero>(
            await page.InfoHero(TitleHeadCatalog.PersonId.ToString())
        );
        NMDetails details = Assert.IsType<NMDetails>(head.Info[0].Props);
        IReadOnlyList<DetailItem> facts = Assert.IsAssignableFrom<IReadOnlyList<DetailItem>>(
            details.Items
        );
        DetailItem birthday = facts.Single(item => item.Id == "birthday");

        Assert.Equal(today!.Name, Assert.IsType<NMTitle>(head.Title!.Props).Name);
        Assert.Equal(today.Biography, Assert.IsType<NMOverview>(head.Info[1].Props).Text);
        Assert.Equal(today.Profile, Assert.IsType<NMCard>(head.Poster!.Props).Poster);
        Assert.Equal(today.PlaceOfBirth, facts.Single(item => item.Id == "place-of-birth").Value);
        Assert.Equal(
            (today.BirthDay?.ToString("yyyy-MM-dd"), today.DeathDay?.ToString("yyyy-MM-dd")),
            (birthday.Date, birthday.Until)
        );
        Assert.Contains(
            $"https://www.imdb.com/name/{today.ExternalIds?.ImdbId}",
            head.Actions!.Select(action => action.Action.Target?.ToString())
        );
    }
}
