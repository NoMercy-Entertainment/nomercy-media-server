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

using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using Xunit;

namespace NoMercy.Tests.Api.Media;

// The web client posts to /home/continue on every home load and swaps the whole
// carousel for the reply, so the reply has to carry the same prev/next chain the
// first load did: previous is the last carousel on the page, next is the first.
[Trait("Category", "Home")]
public class HomeServiceContinueNavigationTests
{
    internal const string FilmTitle = "Film";
    private const int FilmId = 1;
    internal const string ContinueId = "continue";
    internal static readonly string FilmLink = $"/movie/{FilmId}";

    private readonly Guid _userId = Guid.NewGuid();

    internal static Library FilmLibrary() =>
        new()
        {
            Id = Ulid.NewUlid(),
            Title = "Films",
            Type = MediaTypes.MovieMediaType,
        };

    internal static UserData InProgress(Guid userId)
    {
        VideoFile file = new()
        {
            Filename = "film.mkv",
            HostFolder = "/x",
            Duration = "01:00:00",
        };
        return new()
        {
            UserId = userId,
            MovieId = FilmId,
            Movie = new() { Id = FilmId, Title = FilmTitle },
            VideoFileId = file.Id,
            VideoFile = file,
            Time = 60,
        };
    }

    internal static HomeService BuildService(Library filmLibrary, HashSet<UserData> progress)
    {
        HomeParallelData page = PageData(filmLibrary, progress);
        return new(
            HomeRepository(page),
            LibraryRepository(page.Libraries, filmLibrary.Id),
            new Mock<IDbContextFactory<MediaContext>>().Object,
            LibrariesGoldenTests.Client()
        );
    }

    private static List<GenreHomeDto> Genres() =>
        [
            new()
            {
                Id = 28,
                Name = "Action",
                MovieIds = [FilmId],
            },
            new()
            {
                Id = 35,
                Name = "Comedy",
                TvIds = [2],
            },
            new() { Id = 99, Name = "Western" },
        ];

    private static IHomeRepository HomeRepository(HomeParallelData page)
    {
        Mock<IHomeRepository> repository = new();
        SetUpPageQueries(repository, page);
        SetUpGenres(repository, page.GenreItems);
        SetUpTitleQueries(repository);
        return repository.Object;
    }

    private static void SetUpPageQueries(Mock<IHomeRepository> repository, HomeParallelData page)
    {
        repository
            .Setup(home =>
                home.GetHomeParallelDataAsync(
                    userId: It.IsAny<Guid>(),
                    language: It.IsAny<string>(),
                    country: It.IsAny<string>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(page);
        repository
            .Setup(home =>
                home.GetContinueWatchingAsync(
                    userId: It.IsAny<Guid>(),
                    language: It.IsAny<string>(),
                    country: It.IsAny<string>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(page.ContinueWatching);
    }

    private static void SetUpGenres(Mock<IHomeRepository> repository, List<GenreHomeDto> genres)
    {
        repository
            .Setup(home =>
                home.GetHomeGenresAsync(
                    userId: It.IsAny<Guid>(),
                    language: It.IsAny<string>(),
                    take: It.IsAny<int>(),
                    page: 0,
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(genres);
    }

    private static void SetUpTitleQueries(Mock<IHomeRepository> repository)
    {
        HomeTvsAndMoviesData titles = new(
            [new() { Id = 2, Title = "Show" }],
            [new() { Id = FilmId, Title = FilmTitle }]
        );
        repository
            .Setup(home =>
                home.GetHomeTvsAndMoviesAsync(
                    tvIds: It.IsAny<List<int>>(),
                    movieIds: It.IsAny<List<int>>(),
                    language: It.IsAny<string>(),
                    country: It.IsAny<string>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(titles);
        repository
            .Setup(home =>
                home.GetHeroArtworkAsync(
                    id: It.IsAny<int>(),
                    mediaType: It.IsAny<string>(),
                    language: It.IsAny<string>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new HeroArtwork(Poster: null, PosterIsTextless: false, Logo: null));
    }

    private static HomeParallelData PageData(Library filmLibrary, HashSet<UserData> progress)
    {
        Library emptyLibrary = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Nothing yet",
            Type = MediaTypes.TvMediaType,
        };
        return new(
            ContinueWatching: progress,
            GenreItems: Genres(),
            Libraries: [filmLibrary, emptyLibrary],
            AnimeCount: 0,
            MovieCount: 1,
            TvCount: 1
        );
    }

    private static ILibraryRepository LibraryRepository(List<Library> libraries, Ulid filmLibraryId)
    {
        Mock<ILibraryRepository> repository = new();
        foreach (Library library in libraries)
        {
            List<MovieCardDto> movies = (library.Id == filmLibraryId) switch
            {
                true => [new MovieCardDto { Id = FilmId, Title = FilmTitle }],
                false => [],
            };
            SetUpMovieCards(repository, library.Id, movies);
        }

        SetUpTvCards(repository);
        SetUpRandomCards(repository);
        return repository.Object;
    }

    private static void SetUpMovieCards(
        Mock<ILibraryRepository> libraryRepository,
        Ulid libraryId,
        List<MovieCardDto> movies
    ) =>
        libraryRepository
            .Setup(repository =>
                repository.GetLibraryMovieCardsAsync(
                    userId: It.IsAny<Guid>(),
                    libraryId: libraryId,
                    country: It.IsAny<string>(),
                    take: It.IsAny<int>(),
                    skip: It.IsAny<int>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(movies);

    private static void SetUpTvCards(Mock<ILibraryRepository> libraryRepository) =>
        libraryRepository
            .Setup(repository =>
                repository.GetLibraryTvCardsAsync(
                    userId: It.IsAny<Guid>(),
                    libraryId: It.IsAny<Ulid>(),
                    country: It.IsAny<string>(),
                    take: It.IsAny<int>(),
                    skip: It.IsAny<int>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

    private static void SetUpRandomCards(Mock<ILibraryRepository> repository)
    {
        repository
            .Setup(libraries =>
                libraries.GetRandomMovieCardAsync(
                    userId: It.IsAny<Guid>(),
                    language: It.IsAny<string>(),
                    country: It.IsAny<string>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new HomeMovieCardDto { Id = FilmId, Title = FilmTitle });
        repository
            .Setup(libraries =>
                libraries.GetRandomTvCardAsync(
                    userId: It.IsAny<Guid>(),
                    language: It.IsAny<string>(),
                    country: It.IsAny<string>(),
                    ct: It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(value: null);
    }

    private static ContainerProps ContinueCarousel(ComponentResponse response)
    {
        return response
            .Data.Select(envelope => envelope.Props)
            .OfType<ContainerProps>()
            .Single(props => (string)props.Id == ContinueId);
    }

    [Fact]
    public async Task GetHomeContinueContent_KeepsTheNavigationChainOfTheFirstLoad()
    {
        Library filmLibrary = FilmLibrary();
        HomeService service = BuildService(filmLibrary, [InProgress(_userId)]);

        ContainerProps onLoad = ContinueCarousel(await service.GetHomeData(_userId, "en", "US"));
        ContainerProps onRefresh = ContinueCarousel(
            await service.GetHomeContinueContent(_userId, "en", "US", Ulid.NewUlid())
        );

        string? loadPrevious = onLoad.PreviousId;
        string? loadNext = onLoad.NextId;
        string? refreshPrevious = onRefresh.PreviousId;
        string? refreshNext = onRefresh.NextId;

        // Pins the chain itself, so the comparison below cannot pass on two empty ends:
        // library rows come first, genre rows last, and empty rows are not on the page.
        loadPrevious.Should().Be("genre_35");
        loadNext.Should().Be($"library_{filmLibrary.Id}");

        refreshNext.Should().Be(loadNext);
        refreshPrevious.Should().Be(loadPrevious);
    }
}
