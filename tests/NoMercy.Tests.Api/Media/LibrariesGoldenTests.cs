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

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// Today's /libraries answers for fixed data are saved under Golden/ and compared byte for byte.
/// The Play app reads these answers, so they must stay the same while the Rune pages are added.
/// </summary>
[Trait("Category", "Libraries")]
public class LibrariesGoldenTests
{
    internal static readonly Guid Caller = Guid.Parse("00000000-0000-4000-8000-000000000001");
    internal static readonly Ulid FilmsId = Ulid.Parse("01JZ0000000000000000000001");
    private static readonly DateTime Added = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    /// <summary>The made-up data both today's routes and the Rune pages read.</summary>
    internal sealed record Fakes(
        Mock<ILibraryRepository> Libraries,
        Mock<ICollectionRepository> Collections,
        Mock<ISpecialRepository> Specials,
        Mock<IHomeRepository> Home,
        UserPlaylistQueries Playlists
    );

    internal static Fakes FakeData(bool empty = false)
    {
        Mock<ILibraryRepository> libraries = new();
        libraries
            .Setup(r => r.GetLibrariesLite(Caller, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new()
                {
                    Id = FilmsId,
                    Title = "Films",
                    Type = MediaTypes.MovieMediaType,
                },
                new()
                {
                    Id = Ulid.Parse("01JZ0000000000000000000002"),
                    Title = "Songs",
                    Type = "music",
                },
            ]);
        libraries
            .Setup(r => r.GetLibraryItemCountsAsync(Caller, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        libraries
            .Setup(r =>
                r.GetRandomTvCardAsync(
                    Caller,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((HomeTvCardDto?)null);
        libraries
            .Setup(r =>
                r.GetRandomMovieCardAsync(
                    Caller,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new HomeMovieCardDto
                {
                    Id = 11,
                    Title = "Alpha Film",
                    TitleSort = "alpha film",
                    Overview = "A made-up film.",
                    Poster = "/poster.jpg",
                    Backdrop = "/backdrop.jpg",
                    Logo = "/logo.png",
                    VideoFileCount = 1,
                    CreatedAt = Added,
                }
            );

        List<MovieCardDto> movies = empty switch
        {
            true => [],
            false =>
            [
                new()
                {
                    Id = 11,
                    Title = "Alpha Film",
                    TitleSort = "alpha film",
                    Overview = "A made-up film.",
                    Poster = "/poster.jpg",
                    Backdrop = "/backdrop.jpg",
                    VideoFileCount = 1,
                    CreatedAt = Added,
                },
            ],
        };
        List<TvCardDto> shows = empty switch
        {
            true => [],
            false =>
            [
                new()
                {
                    Id = 21,
                    Title = "Beta Show",
                    TitleSort = "beta show",
                    Poster = "/show.jpg",
                    NumberOfEpisodes = 10,
                    EpisodesWithVideo = 3,
                    CreatedAt = Added,
                },
            ],
        };

        libraries
            .Setup(r =>
                r.GetLibraryMovieCardsAsync(
                    Caller,
                    It.IsAny<Ulid>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(movies);
        libraries
            .Setup(r =>
                r.GetLibraryTvCardsAsync(
                    Caller,
                    It.IsAny<Ulid>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(shows);
        libraries
            .Setup(r =>
                r.GetLibraryMovieCardsByTitleAsync(
                    Caller,
                    FilmsId,
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(movies);
        libraries
            .Setup(r =>
                r.GetLibraryTvCardsByTitleAsync(
                    Caller,
                    FilmsId,
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(shows);

        Mock<ICollectionRepository> collections = new();
        collections
            .Setup(r =>
                r.GetCollectionItemCardsAsync(
                    Caller,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        Mock<ISpecialRepository> specials = new();
        specials
            .Setup(r =>
                r.GetSpecialItemCardsAsync(
                    Caller,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        Mock<IHomeRepository> home = new();
        home.Setup(r =>
                r.GetFavoritesAsync(
                    Caller,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new FavoritesData([], [], [], []));

        Guid weekend = Guid.Parse("00000000-0000-4000-8000-000000000002");
        InMemoryMedia media = new(
            new UserPlaylist
            {
                Id = weekend,
                UserId = Caller,
                Name = "Weekend",
                Cover = "/cover.jpg",
            }
        );
        media.Seed(context =>
            context.PlaylistItems.AddRange(
                Enumerable
                    .Range(1, 4)
                    .Select(order => new PlaylistItem
                    {
                        UserPlaylistId = weekend,
                        Kind = PlaylistItemKind.Movie,
                        MovieId = order,
                        Order = order,
                    })
            )
        );

        return new(libraries, collections, specials, home, new UserPlaylistQueries(media));
    }

    /// <summary>The made-up caller on a screen, as the engine reads it from a request.</summary>
    internal static NoMercy.Rune.ClientInfo Client(
        NoMercy.Rune.Screen screen = NoMercy.Rune.Screen.Desktop,
        string language = "en"
    ) =>
        new(
            new(Caller.ToString(), new HashSet<string>()),
            new(screen, NoMercy.Rune.Input.Touch, new HashSet<string>()),
            language,
            "US"
        );

    /// <summary>A row as the engine sends it to a screen: fitted by the kit, or null when it is left out.</summary>
    internal static NoMercy.Kit.Own.NMCarousel? AsSent(
        NoMercy.Kit.Own.NMCarousel row,
        NoMercy.Rune.Screen screen
    )
    {
        ((NoMercy.Rune.IForClient)row).For(Client(screen));

        return row.Build() switch
        {
            null => null,
            _ => row,
        };
    }

    internal static LibraryPagesService ServiceWith(
        Fakes fakes,
        NoMercy.Rune.ClientInfo? client = null
    ) =>
        new(
            fakes.Libraries.Object,
            fakes.Collections.Object,
            fakes.Specials.Object,
            fakes.Home.Object,
            fakes.Playlists,
            client ?? Client()
        );

    private static LibrariesController Controller(bool empty = false)
    {
        Fakes fakes = FakeData(empty);
        DefaultHttpContext http = new()
        {
            User = new(
                new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, Caller.ToString())],
                    "test"
                )
            ),
        };
        http.Request.Headers.AcceptLanguage = "en";
        http.Request.Headers["country"] = "US";

        return new(
            fakes.Libraries.Object,
            ServiceWith(fakes),
            new AnimeThemeQueries(new InMemoryMedia()),
            new AnimeDemographicQueries(new InMemoryMedia()),
            new AnimeSeasonQueries(new InMemoryMedia()),
            new(
                Mock.Of<Microsoft.EntityFrameworkCore.IDbContextFactory<NoMercy.Database.AppDbContext>>()
            ),
            TimeProvider.System,
            new(Mock.Of<NoMercy.Events.IEventBus>())
        )
        {
            ControllerContext = new() { HttpContext = http },
        };
    }

    private static string Text(IActionResult result) =>
        HomeGoldenTests.NumberTheUlids(
            JsonConvert.SerializeObject(
                Assert.IsType<OkObjectResult>(result).Value,
                Formatting.Indented
            )
        );

    [Fact]
    public async Task Mobile_MatchesTheSavedAnswer() =>
        HomeGoldenTests.MatchesGolden("libraries-mobile.json", Text(await Controller().Mobile()));

    [Fact]
    public async Task Tv_MatchesTheSavedAnswer() =>
        HomeGoldenTests.MatchesGolden("libraries-tv.json", Text(await Controller().Tv()));

    [Fact]
    public async Task Library_Grid_MatchesTheSavedAnswer() =>
        HomeGoldenTests.MatchesGolden(
            "library-grid.json",
            Text(await Controller().Library(FilmsId, new()))
        );

    [Fact]
    public async Task Library_RowsByLetter_MatchesTheSavedAnswer() =>
        HomeGoldenTests.MatchesGolden(
            "library-lolomo.json",
            Text(await Controller().Library(FilmsId, new() { Version = "lolomo" }))
        );

    [Fact]
    public async Task Library_Empty_MatchesTheSavedAnswer() =>
        HomeGoldenTests.MatchesGolden(
            "library-empty.json",
            Text(await Controller(empty: true).Library(FilmsId, new()))
        );
}
