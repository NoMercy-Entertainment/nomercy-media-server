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
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Info.Remote;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.TV;
using NoMercy.Tests.Database.Queries.Budget;
using Serilog.Events;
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

    private static TmdbTvShowAppends ShowAppends(bool adult) =>
        new()
        {
            Id = UnheldMovie,
            Name = "The Remote Show",
            Overview = "About a made up remote show.",
            PosterPath = "/show-poster.jpg",
            Adult = adult,
            EpisodeRunTime = [40],
            NumberOfEpisodes = 24,
            FirstAirDate = new(2020, 1, 1),
            ExternalIds = new() { ImdbId = "tt0000042", TvdbId = 77 },
            Genres = [new() { Id = 18, Name = "Drama" }],
        };

    private static ITvShowMetadataProvider Shows(TmdbTvShowAppends? answer)
    {
        Mock<ITvShowMetadataProvider> tmdb = new();
        tmdb.Setup(provider =>
                provider.GetTvShowAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(answer);

        return tmdb.Object;
    }

    private static InfoPageProvider Provider(
        Mock<IMovieMetadataProvider> tmdb,
        bool allowAdult = false,
        ITvShowMetadataProvider? shows = null
    ) =>
        new(
            new TitleInfoQueries(Source.Viewing()),
            new TitleQueries(Source.Viewing()),
            new TitleHeadQueries(Source.Viewing()),
            new SeasonEpisodeQueries(Source.Viewing()),
            new LibraryQueries(Source.Viewing()),
            new RemoteTitles(
                tmdb.Object,
                shows ?? NoTmdb.Shows,
                Mock.Of<IServerConfiguration>(config => config.ShowAdultContent == allowAdult),
                Source.Viewing().Viewer
            )
        );

    [Fact]
    public async Task Hero_ForAMovieTheServerDoesNotHold_IsReadFromTmdb()
    {
        InfoHeroRow? hero = await Provider(Tmdb(Appends(false)))
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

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
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

        Assert.Null(hero);
    }

    [Fact]
    public async Task Hero_ForAnAdultMovieTheServerDoesNotHold_IsShownWhenAdultIsOn()
    {
        InfoHeroRow? hero = await Provider(Tmdb(Appends(true)), allowAdult: true)
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

        Assert.Equal("Made Up Remote Film", hero?.Title.Title);
    }

    [Fact]
    public async Task Hero_ForAMovieTmdbDoesNotKnow_IsNothing()
    {
        InfoHeroRow? hero = await Provider(Tmdb(null))
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

        Assert.Null(hero);
    }

    [Fact]
    public async Task Hero_ForAMovieTheServerHolds_NeverAsksTmdb()
    {
        Mock<IMovieMetadataProvider> tmdb = Tmdb(Appends(false));

        InfoHeroRow? hero = await Provider(tmdb)
            .Hero(MediaTypes.MovieMediaType, HeldMovie, default);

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

        InfoHeroRow? hero = await Provider(tmdb).Hero(MediaTypes.TvMediaType, UnheldMovie, default);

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
    public async Task Hero_WhenTmdbFails_IsNothingAndTheFailureIsLogged()
    {
        Mock<IMovieMetadataProvider> tmdb = new();
        tmdb.Setup(provider =>
                provider.GetMovieAsync(
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new HttpRequestException("tmdb is down"));
        List<LogEntry> logged = [];
        void Collect(LogEntry entry) => logged.Add(entry);
        Logger.LogEmitted += Collect;

        try
        {
            InfoHeroRow? hero = await Provider(tmdb)
                .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

            Assert.Null(hero);
        }
        finally
        {
            Logger.LogEmitted -= Collect;
        }

        Assert.Contains(logged, entry =>
            entry.Type == "moviedb"
            && entry.LogLevel == LogEventLevel.Warning
            && entry.Message.Contains($"{UnheldMovie}")
            && entry.Message.Contains("tmdb is down")
        );
    }

    [Fact]
    public async Task Hero_ForAShowTheServerDoesNotHold_IsReadFromTmdb()
    {
        InfoHeroRow? hero = await Provider(Tmdb(null), shows: Shows(ShowAppends(false)))
            .Hero(MediaTypes.TvMediaType, UnheldMovie, default);

        Assert.Equal("The Remote Show", hero?.Title.Title);
        Assert.Equal(MediaTypes.TvMediaType, hero?.Title.Kind);
        Assert.Equal("remote.show", hero?.Title.TitleSort);
        Assert.Equal(24, hero?.Title.NumberOfItems);
        Assert.Equal(24 * 2400, hero?.Facts.DurationSeconds);
        Assert.Equal("tt0000042", hero?.Facts.ImdbId);
        Assert.Equal("77", hero?.Facts.TvdbId);
        Assert.False(hero?.Available);
    }

    [Fact]
    public async Task Hero_ForAnAdultShowTheServerDoesNotHold_IsRefusedWhenAdultIsOff()
    {
        InfoHeroRow? hero = await Provider(
                Tmdb(null),
                allowAdult: false,
                shows: Shows(ShowAppends(true))
            )
            .Hero(MediaTypes.TvMediaType, UnheldMovie, default);

        Assert.Null(hero);
    }

    [Fact]
    public async Task Hero_ForAMovieTheServerDoesNotHold_SortsTheTitleLikeAHeldMovie()
    {
        TmdbMovieAppends movie = Appends(false);
        movie.Title = "The Remote Film";

        InfoHeroRow? hero = await Provider(Tmdb(movie))
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

        Assert.Equal("The Remote Film".TitleSort(movie.ReleaseDate), hero?.Title.TitleSort);
        Assert.Equal("remote.film", hero?.Title.TitleSort);
    }

    [Fact]
    public async Task Hero_ForAMovieTheServerDoesNotHold_SkipsAGenreWithoutAName()
    {
        TmdbMovieAppends movie = Appends(false);
        movie.Genres =
        [
            new() { Id = 1, Name = null },
            new() { Id = 2, Name = "Drama" },
        ];

        InfoHeroRow? hero = await Provider(Tmdb(movie))
            .Hero(MediaTypes.MovieMediaType, UnheldMovie, default);

        Assert.Equal(["Drama"], hero?.Facts.Genres.Select(genre => genre.Name));
    }

    [Fact]
    public async Task InfoHero_ForAnAdultMovieTheServerDoesNotHold_IsNotFoundWhenAdultIsOff()
    {
        InfoPageController page = InfoPages.From(Provider(Tmdb(Appends(true)), allowAdult: false));

        Assert.Null(await page.InfoHero(MediaTypes.MovieMediaType, UnheldMovie.ToString()));
    }

    [Fact]
    public async Task InfoHero_ForAMovieTheServerDoesNotHold_ShowsTheTmdbHero()
    {
        InfoPageController page = InfoPages.From(Provider(Tmdb(Appends(false))));

        NMInfoHero? hero = await page.InfoHero(MediaTypes.MovieMediaType, UnheldMovie.ToString());

        Assert.NotNull(hero);
    }
}
