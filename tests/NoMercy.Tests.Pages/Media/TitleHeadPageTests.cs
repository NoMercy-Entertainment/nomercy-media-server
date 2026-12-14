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
using NoMercy.MediaProcessing.Shows;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Pages.Media.Watch;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The info and person heads and the episodes row hold what today's endpoints hold for the same data.</summary>
[Trait("Category", "MediaPages")]
public class TitleHeadPageTests
{
    private static readonly BudgetDatabase Source = TitleHeadCatalog.Catalog;

    private static MovieInfoPageController MoviePage() =>
        new(new TitleInfoQueries(Source), new TitleQueries(Source), new TitleHeadQueries(Source))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    private static TvInfoPageController TvPage() =>
        new(
            new TitleInfoQueries(Source),
            new TitleQueries(Source),
            new TitleHeadQueries(Source),
            new SeasonEpisodeQueries(Source),
            new WatchResumeSettings(Moq.Mock.Of<NoMercyQueue.Core.Interfaces.IConfigurationStore>())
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
        ).GetTvAsync(
            BudgetDatabase.Caller,
            TitleHeadCatalog.ShowId,
            "en",
            "US"
        );

        return new(detail!.Tv, "US", detail.Similars, detail.Recommendations);
    }

    [Fact]
    public async Task MovieHead_HoldsTheFactsOfTodaysMovieEndpoint()
    {
        InfoResponseItemDto today = await TodaysMovie();

        NMInfoHead head = Assert.IsType<NMInfoHead>(
            await MoviePage().Head(TitleHeadCatalog.FilmId.ToString())
        );

        Assert.Equal(
            (today.Title, today.Overview, today.Year, today.Duration, today.VoteAverage),
            (head.Title, head.Overview, head.Year, head.Duration, head.VoteAverage)
        );
        Assert.Equal(
            (today.Watched, today.Favorite, today.Watchlist),
            (head.Watched, head.Favorite, head.Watchlist)
        );
        Assert.Equal(
            today.Genres.Select(genre => genre.Name).Order(),
            head.Genres!.Select(genre => genre.Name).Order()
        );
        Assert.Equal(today.Keywords.Order(), head.Keywords!.Select(word => word.Name).Order());
        Assert.Equal(today.ExternalIds?.ImdbId, head.ExternalIds?.ImdbId);
        Assert.Equal(today.Videos.Count(), head.Videos!.Count);
        Assert.Equal(today.Backdrops.Count(), head.Backdrops!.Count);
        Assert.Equal(today.WatchProviders.Count(), head.WatchProviders!.Count);
        Assert.Equal(today.Companies.Count(), head.Companies!.Count);
    }

    [Fact]
    public async Task MovieHead_KeepsTheLikeAndWatchListButtons()
    {
        NMInfoHead head = Assert.IsType<NMInfoHead>(
            await MoviePage().Head(TitleHeadCatalog.FilmId.ToString())
        );

        Assert.Equal(["like", "watch-list"], head.Actions?.Select(action => action.Id));
        Assert.Equal(
            $"/movie/{TitleHeadCatalog.FilmId}/like",
            head.Actions![0].Action.Target?.ToString()
        );
        Assert.True(head.Actions[0].IsOn);
        Assert.True(head.Actions[1].IsOn);
    }

    [Fact]
    public async Task TvHead_HoldsTheFactsOfTodaysTvEndpoint()
    {
        InfoResponseItemDto today = await TodaysShow();

        NMInfoHead head = Assert.IsType<NMInfoHead>(
            await TvPage().Head(TitleHeadCatalog.ShowId.ToString())
        );

        Assert.Equal(
            (today.Title, today.Overview, today.Year, today.Duration, today.VoteAverage),
            (head.Title, head.Overview, head.Year, head.Duration, head.VoteAverage)
        );
        Assert.Equal(today.ExternalIds?.TvdbId?.ToString(), head.ExternalIds?.TvdbId);
        Assert.Equal(today.Networks.Count(), head.Networks!.Count);
    }

    [Fact]
    public async Task TvEpisodes_HoldEveryEpisodeOfTodaysTvEndpoint()
    {
        InfoResponseItemDto today = await TodaysShow();
        List<EpisodeDto> expected =
        [
            .. today.Seasons.SelectMany(season => season.Episodes ?? []),
        ];

        NMCarousel? row = await TvPage().Episodes(TitleHeadCatalog.ShowId.ToString());
        List<NMEpisodeCard> shown =
        [
            .. row!.Items.Select(item => Assert.IsType<NMEpisodeCard>(item.Props)),
        ];

        Assert.Equal(
            expected.Select(episode =>
                (episode.SeasonNumber, episode.EpisodeNumber, episode.Title, episode.Still)
            ),
            shown.Select(card => ((long)card.Season!, (long)card.Episode!, card.Name, card.Still))
        );
        Assert.Equal(
            expected.Select(episode => episode.Link.ToString()),
            shown.Select(card => card.Link?.ToString())
        );
    }

    [Fact]
    public async Task TvEpisodes_CarryTheWatchedProgressOfTheCaller()
    {
        NMCarousel? row = await TvPage().Episodes(TitleHeadCatalog.ShowId.ToString());
        NMEpisodeCard first = Assert.IsType<NMEpisodeCard>(row!.Items[0].Props);

        Assert.Equal(0.5, first.Progress!.Value, 2);
        Assert.False(first.Watched);
    }

    [Fact]
    public async Task PersonHead_HoldsTheFactsOfTodaysPersonEndpoint()
    {
        Person? today = await new PeopleRepository(Source.CreateDbContext()).GetPersonWithCreditsAsync(
            TitleHeadCatalog.PersonId
        );
        PersonPageController page = new(new PersonDetailQueries(Source))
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
