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
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Data.DTOs.Specials;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// The library overview on mobile and TV shows the anime themes, demographics
/// and seasons as carousels, so a phone or TV has a way to reach those pages.
/// </summary>
[Trait("Category", "Unit")]
public class LibrariesAnimeCarouselTests : IDisposable
{
    private static readonly Ulid LibraryId = Ulid.NewUlid();

    private readonly Mock<ILibraryRepository> _libraries = new()
    {
        DefaultValue = DefaultValue.Empty,
    };
    private readonly Mock<IHomeRepository> _home = new() { DefaultValue = DefaultValue.Empty };
    private readonly Mock<ICollectionRepository> _collections = new();
    private readonly Mock<ISpecialRepository> _specials = new();
    private readonly InMemoryMedia _playlistMedia = new();
    private static readonly Guid UserId = Guid.NewGuid();
    private readonly List<InMemoryMedia> _anime = [];
    private readonly NoMercy.Tests.Database.Queries.InMemoryApp _app = new();

    public void Dispose()
    {
        foreach (InMemoryMedia media in _anime)
            media.Dispose();
        _app.Dispose();
        _playlistMedia.Dispose();
    }

    public LibrariesAnimeCarouselTests()
    {
        _libraries
            .Setup(r => r.GetLibrariesLite(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new Library
                {
                    Id = LibraryId,
                    Title = "Anime",
                    Type = "anime",
                },
            ]);
        _libraries
            .Setup(r =>
                r.GetLibraryItemCountsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([]);
        _libraries
            .Setup(r =>
                r.GetLibraryMovieCardsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Ulid>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);
        _libraries
            .Setup(r =>
                r.GetLibraryTvCardsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Ulid>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            // One show, so the library row has content: a lolomo leaves empty rows out.
            .ReturnsAsync([
                new TvCardDto
                {
                    Id = 1,
                    Title = "Show",
                    NumberOfEpisodes = 1,
                    EpisodesWithVideo = 1,
                },
            ]);
        _collections
            .Setup(r =>
                r.GetCollectionItemCardsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);
        _specials
            .Setup(r =>
                r.GetSpecialItemCardsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            // One special, so a section row has content after the anime rows.
            .ReturnsAsync([
                new SpecialCardDto
                {
                    Id = Ulid.NewUlid(),
                    Title = "Special",
                    NumberOfItems = 1,
                    HaveMovies = 1,
                },
            ]);
        _home
            .Setup(r =>
                r.GetFavoritesAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new FavoritesData([], [], [], []));
    }

    private static AnimeGroupSeed Shows() =>
        new AnimeGroupSeed(UserId).Show(1, "Show one").Show(2, "Show two").Show(3, "Show three");

    private static AnimeGroupSeed Anime() =>
        Shows()
            .Theme(1, "Isekai", [1, 2, 3])
            .Demographic(2, "Shounen", [1, 2])
            .Season(3, 2024, "WINTER", [1]);

    private LibrariesController Controller(AnimeGroupSeed? seed = null)
    {
        InMemoryMedia media = seed?.Build() ?? Anime().Build();
        _anime.Add(media);
        return Controller(media);
    }

    private LibrariesController Controller(InMemoryMedia media) =>
        new(
            _libraries.Object,
            new(
                _libraries.Object,
                _collections.Object,
                _specials.Object,
                _home.Object,
                new UserPlaylistQueries(_playlistMedia),
                LibrariesGoldenTests.Client()
            ),
            new AnimeThemeQueries(media),
            new AnimeDemographicQueries(media),
            new AnimeSeasonQueries(media),
            new(_app),
            TimeProvider.System,
            new NoMercy.Events.Library.LibraryScanProgressTracker(
                Mock.Of<NoMercy.Events.IEventBus>()
            )
        )
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new(
                        new ClaimsIdentity(
                            [new(ClaimTypes.NameIdentifier, UserId.ToString())],
                            "test"
                        )
                    ),
                },
            },
        };

    // The rows of the page: a row page answers one NMLolomo that holds them.
    private static JArray Data(IActionResult result)
    {
        JArray data = (JArray)
            JObject.Parse(JsonConvert.SerializeObject(((OkObjectResult)result).Value))["data"]!;
        JToken? lolomo = data.FirstOrDefault(c => (string?)c["component"] == "NMLolomo");
        return lolomo switch
        {
            null => data,
            _ => (JArray)lolomo["props"]!["items"]!,
        };
    }

    // The envelope id is generated; the carousel's own id is in its props.
    private static List<string> Ids(JArray data) =>
        [.. data.Select(c => (string)c["props"]!["id"]!)];

    private static JToken Carousel(JArray data, string id) =>
        data.First(c => (string)c["props"]!["id"]! == id);

    [Fact]
    public async Task Tv_ShowsThemesDemographicsAndSeasons_BetweenLibrariesAndSections()
    {
        List<string> ids = Ids(Data(await Controller().Tv()));

        // Favorites, lists and collections are empty here, and a lolomo leaves empty rows out.
        Assert.Equal(
            [
                $"library_{LibraryId}",
                "anime_themes",
                "anime_demographics",
                "anime_seasons",
                "library_specials",
            ],
            ids
        );
    }

    [Fact]
    public async Task Mobile_ShowsThemesDemographicsAndSeasons_BeforeTheSections()
    {
        List<string> ids = Ids(Data(await Controller().Mobile()));

        int themes = ids.IndexOf("anime_themes");
        Assert.True(themes > 0, string.Join(", ", ids));
        Assert.Equal(
            ["anime_themes", "anime_demographics", "anime_seasons"],
            ids[themes..(themes + 3)]
        );
    }

    [Theory]
    [InlineData("anime_themes", "/anime/themes")]
    [InlineData("anime_demographics", "/anime/demographics")]
    [InlineData("anime_seasons", "/anime/seasons")]
    public async Task EachAnimeCarousel_LinksToItsShowAllPage_AndHoldsGroupCards(
        string id,
        string link
    )
    {
        foreach (
            IActionResult result in new[] { await Controller().Tv(), await Controller().Mobile() }
        )
        {
            JToken carousel = Carousel(Data(result), id);
            Assert.Equal(link, (string)carousel["props"]!["more_link"]!);
            JArray items = (JArray)carousel["props"]!["items"]!;
            Assert.NotEmpty(items);
            Assert.All(items, item =>
                Assert.Equal(ComponentTypes.GroupCard, (string)item["component"]!)
            );
        }
    }

    [Fact]
    public async Task TheChain_RunsFromTheLastLibraryThroughTheAnimeCarouselsToTheSections()
    {
        JArray data = Data(await Controller().Tv());

        Assert.Equal(
            "anime_themes",
            (string)Carousel(data, $"library_{LibraryId}")["props"]!["next_id"]!
        );
        Assert.Equal(
            $"library_{LibraryId}",
            (string)Carousel(data, "anime_themes")["props"]!["previous_id"]!
        );
        Assert.Equal(
            "library_specials",
            (string)Carousel(data, "anime_seasons")["props"]!["next_id"]!
        );
        Assert.Equal(
            "anime_seasons",
            (string)Carousel(data, "library_specials")["props"]!["previous_id"]!
        );
    }

    [Fact]
    public async Task NoThemedTitles_ShowsNoAnimeCarousels()
    {
        AnimeGroupSeed seed = Shows().Theme(1, "Isekai", []);

        Assert.DoesNotContain(Ids(Data(await Controller(seed).Tv())), id =>
            id.StartsWith("anime_")
        );
        Assert.DoesNotContain(Ids(Data(await Controller(seed).Mobile())), id =>
            id.StartsWith("anime_")
        );
    }

    [Fact]
    public async Task OnlyMusicLibraries_ShowsNoAnimeCarousels()
    {
        _libraries
            .Setup(r => r.GetLibrariesLite(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new Library
                {
                    Id = LibraryId,
                    Title = "Music",
                    Type = "music",
                },
            ]);

        Assert.DoesNotContain(Ids(Data(await Controller().Tv())), id => id.StartsWith("anime_"));
    }

    [Fact]
    public async Task ASeededThemeAndDemographicWithoutTitles_AreLeftOutOfTheCarousels()
    {
        // A themed title the user cannot see keeps the groups on, but the visible counts stay 0.
        AnimeGroupSeed seed = Shows()
            .HiddenShow(50)
            .Theme(1, "Isekai", [])
            .Demographic(2, "Shounen", [])
            .Theme(9, "Other", [50]);

        JArray data = Data(await Controller(seed).Tv());

        Assert.DoesNotContain("anime_themes", Ids(data));
        Assert.DoesNotContain("anime_demographics", Ids(data));
    }

    [Fact]
    public async Task AnEmptyGroup_IsLeftOut_AndTheChainSkipsIt()
    {
        AnimeGroupSeed seed = Shows().Theme(1, "Isekai", [1, 2, 3]).Season(3, 2024, "WINTER", [1]);

        JArray data = Data(await Controller(seed).Tv());

        Assert.DoesNotContain("anime_demographics", Ids(data));
        Assert.Equal("anime_seasons", (string)Carousel(data, "anime_themes")["props"]!["next_id"]!);
    }

    [Fact]
    public async Task TheServerSetting_PicksTheOrder_AndAMissingSettingUsesTheDefault()
    {
        using (NoMercy.Database.AppDbContext context = _app.CreateDbContext())
        {
            context.Configuration.Add(
                new NoMercy.Database.Models.Common.Configuration
                {
                    Key = ServerConfigurationKeys.AnimeCarouselOrderThemes,
                    Value = "most_titles",
                }
            );
            context.SaveChanges();
        }

        JArray data = Data(await Controller(OrderSeed()).Tv());

        // MostTitles puts the bigger theme first; the unset seasons use Newest.
        Assert.Equal(["Big", "Small"], Titles(data, "anime_themes"));
        Assert.Equal(["2024", "2023"], Years(data));
    }

    private AnimeGroupSeed OrderSeed() =>
        Shows()
            .Theme(10, "Small", [1])
            .Theme(11, "Big", [1, 2, 3])
            .Season(4, 2023, "FALL", [1])
            .Season(5, 2024, "WINTER", [1]);

    private static List<string> Titles(JArray data, string id) =>
        [
            .. ((JArray)Carousel(data, id)["props"]!["items"]!).Select(item =>
                (string)item["props"]!["data"]!["title"]!
            ),
        ];

    private static List<string> Years(JArray data) =>
        [
            .. ((JArray)Carousel(data, "anime_seasons")["props"]!["items"]!).Select(item =>
                (string)item["props"]!["data"]!["year"]!
            ),
        ];
}
