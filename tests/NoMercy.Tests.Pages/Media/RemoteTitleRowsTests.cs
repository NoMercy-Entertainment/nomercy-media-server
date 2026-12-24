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
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Info.Remote;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.Season;
using NoMercy.Providers.TMDB.Models.Shared;
using NoMercy.Providers.TMDB.Models.TV;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using Screen = NoMercy.Rune.Screen;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The page of a title the server does not hold has the rows and facts TMDB knows, as today's page does.</summary>
[Trait("Category", "MediaPages")]
public class RemoteTitleRowsTests
{
    private static readonly BudgetDatabase Source = InfoBaselineCatalog.Catalog;

    private const string Show = MediaTypes.TvMediaType;
    private const string Movie = MediaTypes.MovieMediaType;
    private const int Unheld = 9100123;

    private static readonly TmdbCast[] Cast =
    [
        new()
        {
            Id = 1,
            Name = "Second Face",
            Character = "Two",
            Order = 1,
            ProfilePath = "/2.jpg",
        },
        new()
        {
            Id = 2,
            Name = "First Face",
            Character = "One",
            Order = 0,
            ProfilePath = "/1.jpg",
        },
        new()
        {
            Id = 3,
            Name = "No Picture",
            Character = "Three",
            Order = 0,
        },
        new()
        {
            Id = 2,
            Name = "First Face",
            Character = "Again",
            Order = 5,
            ProfilePath = "/1.jpg",
        },
    ];

    private static readonly TmdbCrew[] Crew =
    [
        new()
        {
            Id = 11,
            Name = "Wanda Writer",
            Job = "Writer",
            ProfilePath = "/w.jpg",
        },
        new()
        {
            Id = 12,
            Name = "Dora Director",
            Job = "Director",
            ProfilePath = "/d.jpg",
        },
    ];

    private static readonly TmdbImages Images = new()
    {
        Posters =
        [
            new() { FilePath = "/low.jpg", VoteAverage = 1 },
            new()
            {
                FilePath = "/french.jpg",
                VoteAverage = 9,
                Iso6391 = "fr",
            },
            new()
            {
                FilePath = "/high.jpg",
                VoteAverage = 5,
                Iso6391 = "en",
            },
        ],
        Backdrops = [new() { FilePath = "/wide.jpg" }],
        Logos =
        [
            new()
            {
                FilePath = "/logo-fr.png",
                VoteAverage = 9,
                Iso6391 = "fr",
            },
            new()
            {
                FilePath = "/logo-en.png",
                VoteAverage = 2,
                Iso6391 = "en",
            },
        ],
    };

    private static readonly TmdbWatchProviders Services = new()
    {
        TmdbWatchProviderResults = new()
        {
            ["US"] = new()
            {
                Link = new("https://example.com/us"),
                FlatRate =
                [
                    Service(1, priority: 2),
                    Service(2, priority: 8),
                ],
                Buy = [Service(1, priority: 2)],
            },
            ["NL"] = new() { FlatRate = [Service(3, priority: 9)] },
        },
    };

    private static TmdbPaymentDetails Service(int id, int priority) =>
        new()
        {
            ProviderId = id,
            ProviderName = $"Service {id}",
            DisplayPriority = priority,
        };

    private static TmdbTvShowAppends RemoteShow =>
        new()
        {
            Id = Unheld,
            Name = "The Remote Show",
            Seasons =
            [
                new() { SeasonNumber = 0, Name = "Specials" },
                new() { SeasonNumber = 2, Name = "The Second" },
                new() { SeasonNumber = 1, Name = "The First" },
            ],
            Images = Images,
            Credits = new() { Cast = Cast, Crew = Crew },
            WatchProviders = Services,
            CreatedBy = [new() { Id = 21, Name = "Cora Creator" }],
            Networks = [new() { Id = 31, Name = "Made Up Network" }],
            ProductionCompanies = [new() { Id = 41, Name = "Made Up Company" }],
            Keywords = new() { Results = [new() { Id = 51, Name = "goddess" }] },
            ContentRatings = new()
            {
                Results =
                [
                    new() { Iso31661 = "DE", Rating = "12" },
                    new() { Iso31661 = "US", Rating = "TV-14" },
                ],
            },
            Videos = new()
            {
                Results =
                [
                    new()
                    {
                        Key = "clip",
                        Type = "Clip",
                        Site = "YouTube",
                    },
                    new()
                    {
                        Key = "trailer",
                        Type = "Trailer",
                        Site = "YouTube",
                    },
                ],
            },
            Recommendations = new()
            {
                Results =
                [
                    new()
                    {
                        Id = 61,
                        Name = "Next Show",
                        PosterPath = "/next.jpg",
                    },
                    new() { Id = 62, Name = "No Poster" },
                    new()
                    {
                        Id = 63,
                        Name = "Adult",
                        PosterPath = "/adult.jpg",
                        Adult = true,
                    },
                ],
            },
            Similar = new()
            {
                Results =
                [
                    new()
                    {
                        Id = 71,
                        Name = "Like It",
                        PosterPath = "/l.jpg",
                    },
                ],
            },
        };

    private static TmdbMovieAppends RemoteMovie =>
        new()
        {
            Id = Unheld,
            Title = "Made Up Remote Film",
            Credits = new() { Cast = Cast, Crew = Crew },
            ReleaseDates = new()
            {
                Results =
                [
                    new()
                    {
                        Iso31661 = "US",
                        ReleaseDates =
                        [
                            new() { Certification = "" },
                            new() { Certification = "PG" },
                        ],
                    },
                ],
            },
            Recommendations = new()
            {
                Results =
                [
                    new()
                    {
                        Id = 81,
                        Title = "Next Film",
                        PosterPath = "/film.jpg",
                    },
                ],
            },
        };

    private static InfoPageProvider Provider(
        IMovieMetadataProvider movies,
        ITvShowMetadataProvider shows
    ) =>
        new(
            new TitleInfoQueries(Source.Viewing()),
            new TitleQueries(Source.Viewing()),
            new TitleHeadQueries(Source.Viewing()),
            new SeasonEpisodeQueries(Source.Viewing()),
            new LibraryQueries(Source.Viewing()),
            new RemoteTitles(movies, shows, NoTmdb.Config, Source.Viewing().Viewer)
        );

    private static ITvShowMetadataProvider Shows =>
        Mock.Of<ITvShowMetadataProvider>(tmdb =>
            tmdb.GetTvShowAsync(Unheld, "en", default)
                == Task.FromResult<TmdbTvShowAppends?>(RemoteShow)
            && tmdb.GetSeasonAsync(Unheld, 1, "en", default)
                == Task.FromResult<TmdbSeasonDetails?>(Season(1, "The First"))
            && tmdb.GetSeasonAsync(Unheld, 2, "en", default)
                == Task.FromResult<TmdbSeasonDetails?>(Season(2, "The Second"))
        );

    private static TmdbSeasonDetails Season(int number, string name) =>
        new()
        {
            SeasonNumber = number,
            Name = name,
            Episodes =
            [
                new()
                {
                    Id = 900 + number,
                    SeasonNumber = number,
                    EpisodeNumber = 1,
                    Name = $"{name} Episode",
                    StillPath = "/still.jpg",
                    AirDate = new(2020, 1, number),
                },
            ],
        };

    private static IMovieMetadataProvider Movies =>
        Mock.Of<IMovieMetadataProvider>(tmdb =>
            tmdb.GetMovieAsync(Unheld, "en", default)
            == Task.FromResult<TmdbMovieAppends?>(RemoteMovie)
        );

    private static InfoPageProvider Page => Provider(Movies, Shows);

    private static async Task<InfoHeroRow> HeroOf(string kind) =>
        await Page.Hero(kind, Unheld, default) ?? throw new InvalidOperationException("no hero");

    [Theory]
    [InlineData(Show)]
    [InlineData(Movie)]
    public async Task Cast_IsEachPersonOnce_ByRole_PicturesFirst(string kind)
    {
        List<PersonRow> cast = await Page.Cast(kind, Unheld, default);

        Assert.Equal([2, 1, 3], cast.Select(person => person.Id));
        Assert.Equal(["One", "Two", "Three"], cast.Select(person => person.Credit));
    }

    [Theory]
    [InlineData(Show)]
    [InlineData(Movie)]
    public async Task Crew_IsNamedByJob(string kind)
    {
        List<PersonRow> crew = await Page.Crew(kind, Unheld, default);

        Assert.Equal(["Director", "Writer"], crew.Select(person => person.Credit));
    }

    [Fact]
    public async Task WriterAndDirector_IsTheWriterThenTheDirector()
    {
        List<PersonRow> people = await Page.WriterAndDirector(Show, Unheld, default);

        Assert.Equal(["Wanda Writer", "Dora Director"], people.Select(person => person.Name));
    }

    [Fact]
    public async Task Images_AreEnglishOrWithoutLanguage_BestVoteFirst()
    {
        List<TitlePicture> posters = await Page.Images(
            Show,
            Unheld,
            InfoPageProvider.PosterType,
            default
        );
        List<TitlePicture> backdrops = await Page.Images(
            Show,
            Unheld,
            InfoPageProvider.BackdropType,
            default
        );

        Assert.Equal(["/high.jpg", "/low.jpg"], posters.Select(picture => picture.FilePath));
        Assert.Equal(["/wide.jpg"], backdrops.Select(picture => picture.FilePath));
    }

    [Fact]
    public async Task Related_LeavesOutAdultTitlesAndTitlesWithoutAPoster()
    {
        List<TitleCardRow> next = await Page.Related(
            RelatedKind.Recommendations,
            Show,
            Unheld,
            default
        );
        List<TitleCardRow> similar = await Page.Related(RelatedKind.Similar, Show, Unheld, default);

        Assert.Equal([61], next.Select(title => title.Id));
        Assert.Equal([71], similar.Select(title => title.Id));
    }

    [Fact]
    public async Task Related_OfAMovie_AreMovies()
    {
        List<TitleCardRow> next = await Page.Related(
            RelatedKind.Recommendations,
            Movie,
            Unheld,
            default
        );

        TitleCardRow film = Assert.Single(next);
        Assert.Equal((Movie, 81, "Next Film"), (film.Kind, film.Id, film.Title));
    }

    [Fact]
    public async Task Hero_HasTheLogoTheTrailerAndTheRatingOfTheCountry()
    {
        InfoHeroRow hero = await HeroOf(Show);

        Assert.Equal("/logo-en.png", hero.Title.Logo);
        Assert.Equal("TV-14", hero.Facts.Certification);
        Assert.Equal(["trailer"], hero.Facts.Videos.Select(video => video.Src));
    }

    [Fact]
    public async Task Hero_HasEveryTagList()
    {
        TitleHeadFacts facts = (await HeroOf(Show)).Facts;

        Assert.Equal(["goddess"], facts.Keywords.Select(tag => tag.Name));
        Assert.Equal(["Made Up Company"], facts.Companies.Select(tag => tag.Name));
        Assert.Equal(["Made Up Network"], facts.Networks.Select(tag => tag.Name));
        Assert.Equal(["Cora Creator"], facts.Creators.Select(tag => tag.Name));
        Assert.Equal(["Wanda Writer"], facts.Writers.Select(tag => tag.Name));
        Assert.Equal(["Dora Director"], facts.Directors.Select(tag => tag.Name));
    }

    [Fact]
    public async Task Hero_NamesEachServiceOfTheCountryOnce_HighestPriorityFirst()
    {
        TitleHeadFacts facts = (await HeroOf(Show)).Facts;

        Assert.Equal([2, 1], facts.Providers.Select(service => service.ProviderId));
        Assert.All(facts.Providers, service =>
            Assert.Equal("https://example.com/us", service.Link)
        );
    }

    [Fact]
    public async Task Hero_OfAMovie_HasTheFirstRatingWithAText() =>
        Assert.Equal("PG", (await HeroOf(Movie)).Facts.Certification);

    [Fact]
    public async Task Rows_OfOnePage_ReadTmdbOnce()
    {
        Mock<ITvShowMetadataProvider> shows = Mock.Get(Shows);
        InfoPageProvider page = Provider(NoTmdb.Movies, shows.Object);

        await page.Hero(Show, Unheld, default);
        await page.Cast(Show, Unheld, default);
        await page.Crew(Show, Unheld, default);

        shows.Verify(tmdb => tmdb.GetTvShowAsync(Unheld, "en", default), Times.Once);
    }

    [Fact]
    public async Task EmptyRow_OfAHeldTitle_StaysEmpty()
    {
        const int held = InfoBaselineCatalog.FullFilmId;
        IMovieMetadataProvider movies = Mock.Of<IMovieMetadataProvider>(tmdb =>
            tmdb.GetMovieAsync(held, "en", default)
            == Task.FromResult<TmdbMovieAppends?>(RemoteMovie)
        );

        InfoPageProvider page = Provider(movies, NoTmdb.Shows);

        Assert.Empty(await page.Images(Movie, held, "no such type", default));
        Mock.Get(movies).VerifyNoOtherCalls();
    }

    private static Task<NMRowPicker?> SeasonsOn(Screen screen, ITvShowMetadataProvider shows) =>
        InfoPages.From(Provider(NoTmdb.Movies, shows), screen).Seasons(Show, Unheld.ToString());

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    [InlineData(Screen.Tv)]
    public async Task Seasons_AreInOrderWithoutTheSpecials(Screen screen)
    {
        NMRowPicker? seasons = await SeasonsOn(screen, Shows);

        Assert.Equal(
            ["1 - The First", "2 - The Second"],
            seasons?.Rows.Select(row => Assert.IsType<NMCarousel>(row.Props).Title?.Key)
        );
    }

    [Fact]
    public async Task Episodes_ShowWhatTmdbKnowsAndCannotPlay()
    {
        NMRowPicker? seasons = await SeasonsOn(Screen.Phone, Shows);

        NMCarousel first = Assert.IsType<NMCarousel>(seasons?.Rows.First().Props);
        NMEpisodeCard card = Assert.IsType<NMEpisodeCard>(Assert.Single(first.Items).Props);
        Assert.Equal(
            ("The First Episode", "/still.jpg", "2020-01-01"),
            (card.Name, card.Still, card.AirDate)
        );
        Assert.True(card.Unavailable);
        Assert.Null(card.Link);
    }

    // Today's desktop page has no seasons row for a show the server lacks.
    [Fact]
    public async Task Seasons_OnTheDesktop_AreNotThere() =>
        Assert.Null(await SeasonsOn(Screen.Desktop, Shows));

    [Fact]
    public async Task Season_ThatTmdbCannotGive_IsLeftOut()
    {
        ITvShowMetadataProvider shows = Shows;
        Mock.Get(shows)
            .Setup(tmdb => tmdb.GetSeasonAsync(Unheld, 1, "en", default))
            .ThrowsAsync(new HttpRequestException("tmdb is down"));

        NMRowPicker? seasons = await SeasonsOn(Screen.Phone, shows);

        Assert.Single(seasons?.Rows ?? []);
    }

    [Fact]
    public async Task Page_ShowsTheCastRow()
    {
        NMCarousel? cast = await InfoPages.From(Page).Cast(Show, Unheld.ToString());

        Assert.Equal(3, cast?.Items?.Count());
    }
}
