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

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using I18N.DotNet;
using Microsoft.EntityFrameworkCore;
using Moq;
using Newtonsoft.Json;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// Today's /home answer for fixed data is saved under Golden/ and compared byte for byte.
/// The Play app reads this answer, so it must stay the same while the Rune page is added beside it.
/// Set NOMERCY_UPDATE_GOLDEN=1 to write the files again.
/// </summary>
[Trait("Category", "Home")]
public partial class HomeGoldenTests
{
    private static string GoldenPath(string name, [CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "Golden", name);

    internal static HomeService ServiceWith(
        HomeParallelData parallel,
        Library library,
        bool withMovie,
        bool liked = false,
        NoMercy.Rune.ClientInfo? client = null
    )
    {
        Mock<IHomeRepository> homeRepository = new();
        homeRepository
            .Setup(r =>
                r.IsLikedAsync(It.IsAny<Guid>(), 11, "movie", It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(liked);
        homeRepository
            .Setup(r =>
                r.GetHomeParallelDataAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>())
            )
            .ReturnsAsync(parallel);
        homeRepository
            .Setup(r =>
                r.GetHomeTvsAndMoviesAsync(
                    It.IsAny<List<int>>(),
                    It.IsAny<List<int>>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(
                new HomeTvsAndMoviesData(
                    [],
                    withMovie switch
                    {
                        true =>
                        [
                            new()
                            {
                                Id = 11,
                                Title = "Test Film",
                                TitleSort = "test film",
                                Overview = "A made-up film.",
                                Poster = "/poster.jpg",
                                Backdrop = "/backdrop.jpg",
                                Logo = "/logo.png",
                                ColorPalette = null,
                                VideoFileCount = 1,
                                CreatedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                                ReleaseDate = new(2025, 6, 7, 0, 0, 0, DateTimeKind.Utc),
                            },
                        ],
                        false => [],
                    }
                )
            );
        homeRepository
            .Setup(r =>
                r.GetHeroArtworkAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>())
            )
            .ReturnsAsync(new HeroArtwork(null, false, null));

        Mock<ILibraryRepository> libraryRepository = new();
        libraryRepository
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
            .ReturnsAsync(
                withMovie switch
                {
                    true =>
                    [
                        new MovieCardDto
                        {
                            Id = 11,
                            Title = "Test Film",
                            Poster = "/poster.jpg",
                            CreatedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                        },
                    ],
                    false => [],
                }
            );
        libraryRepository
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
            .ReturnsAsync([]);

        return new(
            homeRepository.Object,
            libraryRepository.Object,
            new Mock<IDbContextFactory<MediaContext>>().Object,
            client ?? LibrariesGoldenTests.Client()
        );
    }

    internal static Library TestLibrary() =>
        new()
        {
            Id = Ulid.Parse("01JZ0000000000000000000001"),
            Title = "Films",
            Type = MediaTypes.MovieMediaType,
        };

    private static async Task<string> Answer(string? version, bool empty, bool manager)
    {
        Localizer localizer = new();
        localizer.LoadXML(typeof(HomeService).Assembly, "Resources.I18N.xml", "en");
        LocalizationHelper.UseForCurrentRequest(localizer);

        Library library = TestLibrary();
        GenreHomeDto genre = new()
        {
            Id = 28,
            Name = "Action",
            MovieIds = [11],
        };
        HomeParallelData parallel = empty switch
        {
            true => new([], [], [], 0, 0, 0),
            false => new([], [genre], [library], 0, 1, 0),
        };

        HomeService service = ServiceWith(parallel, library, withMovie: !empty);
        ComponentResponse response = await service.GetHomeData(
            Guid.Parse("00000000-0000-4000-8000-000000000001"),
            "en",
            "US",
            version,
            manager
        );

        return NumberTheUlids(JsonConvert.SerializeObject(response, Formatting.Indented));
    }

    // Component ids are fresh ULIDs per request: the same id keeps the same number in the saved text.
    internal static string NumberTheUlids(string json)
    {
        Dictionary<string, string> numbers = [];

        return UlidText()
            .Replace(json, match =>
            {
                if (!numbers.TryGetValue(match.Value, out string? number))
                    numbers[match.Value] = number = $"\"ulid-{numbers.Count + 1}\"";

                return number;
            });
    }

    [GeneratedRegex(
        "\"[0-9A-HJKMNP-TV-Z]{26}\"",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex UlidText();

    internal static void MatchesGolden(string name, string actual)
    {
        string path = GoldenPath(name);

        if (Environment.GetEnvironmentVariable("NOMERCY_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
        }

        Assert.Equal(File.ReadAllText(path), actual);
    }

    [Fact]
    public async Task Home_Desktop_MatchesTheSavedAnswer() =>
        MatchesGolden("home-desktop.json", await Answer(null, empty: false, manager: false));

    [Fact]
    public async Task Home_Lolomo_MatchesTheSavedAnswer() =>
        MatchesGolden("home-lolomo.json", await Answer("lolomo", empty: false, manager: false));

    [Fact]
    public async Task Home_NoLibrariesForAManager_MatchesTheSavedAnswer() =>
        MatchesGolden("home-empty-manager.json", await Answer(null, empty: true, manager: true));
}
