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

using Moq;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Media.Info;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using Screen = NoMercy.Rune.Screen;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A movie the server does not hold is read from TMDB, as the old movie endpoint does; an adult one is refused unless the server allows adult content.</summary>
[Trait("Category", "MediaPages")]
public class InfoTmdbFallbackTests
{
    private static readonly BudgetDatabase Source = InfoBaselineCatalog.Catalog;

    private const int HeldMovie = InfoBaselineCatalog.FullFilmId;
    private const int UnheldMovie = 9100123;

    private static TmdbMovieAppends Appends(bool adult) =>
        new()
        {
            Id = UnheldMovie,
            Title = "Made Up Remote Film",
            Overview = "About a made up remote film.",
            PosterPath = "/remote-poster.jpg",
            BackdropPath = "/remote-backdrop.jpg",
            Adult = adult,
            Runtime = 95,
            ReleaseDate = new(2019, 5, 1),
        };

    private static Mock<IMovieMetadataProvider> Tmdb(TmdbMovieAppends? answer)
    {
        Mock<IMovieMetadataProvider> tmdb = new();
        tmdb.Setup(provider =>
                provider.GetMovieAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(answer);

        return tmdb;
    }

    private static InfoPageProvider Provider(
        Mock<IMovieMetadataProvider> tmdb,
        bool allowAdult = false
    ) =>
        new(
            new TitleInfoQueries(Source.Viewing()),
            new TitleQueries(Source.Viewing()),
            new TitleHeadQueries(Source.Viewing()),
            new SeasonEpisodeQueries(Source.Viewing()),
            tmdb.Object,
            Mock.Of<IServerConfiguration>(config => config.ShowAdultContent == allowAdult)
        );

    [Fact]
    public async Task Hero_ForAMovieTheServerDoesNotHold_IsReadFromTmdb()
    {
        InfoHeroRow? hero = await Provider(Tmdb(Appends(false)))
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, "en", default);

        Assert.NotNull(hero);
        Assert.Equal("Made Up Remote Film", hero.Title.Title);
        Assert.Equal(UnheldMovie, hero.Title.Id);
        Assert.Equal(MediaTypes.MovieMediaType, hero.Title.Kind);
        Assert.False(hero.Available);
    }

    [Fact]
    public async Task Hero_ForAnAdultMovieTheServerDoesNotHold_IsRefusedWhenAdultIsOff()
    {
        InfoHeroRow? hero = await Provider(Tmdb(Appends(true)), allowAdult: false)
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, "en", default);

        Assert.Null(hero);
    }

    [Fact]
    public async Task Hero_ForAnAdultMovieTheServerDoesNotHold_IsShownWhenAdultIsOn()
    {
        InfoHeroRow? hero = await Provider(Tmdb(Appends(true)), allowAdult: true)
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, "en", default);

        Assert.Equal("Made Up Remote Film", hero?.Title.Title);
    }

    [Fact]
    public async Task Hero_ForAMovieTmdbDoesNotKnow_IsNothing()
    {
        InfoHeroRow? hero = await Provider(Tmdb(null))
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, "en", default);

        Assert.Null(hero);
    }

    [Fact]
    public async Task Hero_ForAMovieTheServerHolds_NeverAsksTmdb()
    {
        Mock<IMovieMetadataProvider> tmdb = Tmdb(Appends(false));

        InfoHeroRow? hero = await Provider(tmdb)
            .Hero(MediaTypes.MovieMediaType, HeldMovie, "en", default);

        Assert.NotNull(hero);
        tmdb.Verify(
            provider =>
                provider.GetMovieAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task Hero_ForAShowTheServerDoesNotHold_NeverAsksTmdbForAMovie()
    {
        Mock<IMovieMetadataProvider> tmdb = Tmdb(Appends(false));

        InfoHeroRow? hero = await Provider(tmdb)
            .Hero(MediaTypes.TvMediaType, UnheldMovie, "en", default);

        Assert.Null(hero);
        tmdb.Verify(
            provider =>
                provider.GetMovieAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task InfoHero_ForAnAdultMovieTheServerDoesNotHold_IsNotFoundWhenAdultIsOff()
    {
        InfoPageController page = new(Provider(Tmdb(Appends(true)), allowAdult: false))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        Assert.Null(await page.InfoHero(MediaTypes.MovieMediaType, UnheldMovie.ToString()));
    }

    [Fact]
    public async Task InfoHero_ForAMovieTheServerDoesNotHold_ShowsTheTmdbHero()
    {
        InfoPageController page = new(Provider(Tmdb(Appends(false))))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

        NMInfoHero? hero = await page.InfoHero(MediaTypes.MovieMediaType, UnheldMovie.ToString());

        Assert.NotNull(hero);
    }
}
