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

using System.Net;
using FluentAssertions;
using NoMercy.MediaProcessing.Files;
using NoMercy.NmSystem.Domain;
using NoMercy.Providers.Helpers;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.TV;
using NoMercy.Tests.Common.Providers;

namespace NoMercy.Tests.MediaProcessing.Files;

[Collection("HttpClientProvider")]
public class TmdbTitlePickerTests : ProviderHttpHarness
{
    private const int Animation = 16;
    private const int Drama = 18;

    public TmdbTitlePickerTests()
        : base("TMDB")
    {
        ScriptOtherNames("tv", 1);
        ScriptOtherNames("tv", 2);
    }

    public override void Dispose()
    {
        base.Dispose();
        HttpClientProvider.Initialize(new TmdbMockHttpClientFactory());
        GC.SuppressFinalize(this);
    }

    private void ScriptOtherNames(string kind, int id, params string[] names)
    {
        string list = string.Join(
            ",",
            names.Select(name => $$"""{"iso_3166_1":"JP","title":"{{name}}","type":"romaji"}""")
        );
        string field = kind == "tv" ? "results" : "titles";
        Handler.WhenGet(
            $"/{kind}/{id}/alternative_titles",
            MockResponse.Json(HttpStatusCode.OK, $$"""{"id":{{id}},"{{field}}":[{{list}}]}""")
        );
    }

    private static TmdbTvShow Show(int id, string name, DateTime? firstAired, int genre) =>
        new()
        {
            Id = id,
            Name = name,
            OriginalName = "薬草園の日記",
            FirstAirDate = firstAired,
            GenreIds = [genre],
        };

    private static async Task<int?> PickAsync(
        string libraryType,
        string title,
        params TmdbTvShow[] results
    ) => (await TmdbTitlePicker.PickShowAsync(results, title, year: null, libraryType))?.Id;

    [Theory]
    [InlineData(MediaTypes.AnimeMediaType)]
    [InlineData(MediaTypes.TvMediaType)]
    public async Task A_twin_that_is_only_announced_loses(string libraryType)
    {
        int? picked = await PickAsync(
            libraryType,
            "The Herb Garden Diaries",
            Show(1, "The Herb Garden Diaries", new(2023, 10, 22), Animation),
            Show(2, "The Herb Garden Diaries", null, Drama)
        );

        picked.Should().Be(1);
    }

    [Fact]
    public async Task An_anime_library_takes_the_animated_twin()
    {
        TmdbTvShow liveAction = Show(1, "Sea Kings", new(2023, 8, 31), Drama);
        TmdbTvShow animated = Show(2, "Sea Kings", new(1999, 10, 20), Animation);

        (await PickAsync(MediaTypes.AnimeMediaType, "Sea Kings", liveAction, animated))
            .Should()
            .Be(2);
    }

    [Fact]
    public async Task Two_aired_twins_in_a_tv_library_stay_a_question()
    {
        (
            await PickAsync(
                MediaTypes.TvMediaType,
                "Sea Kings",
                Show(1, "Sea Kings", new(2023, 8, 31), Drama),
                Show(2, "Sea Kings", new(1999, 10, 20), Animation)
            )
        )
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task A_release_under_another_name_of_the_show_finds_it()
    {
        ScriptOtherNames(
            "tv",
            3,
            "Botan, Her Drunken Look Is a Lily",
            "Kaede Botan, Yoeru Sugata wa Yuri no Hana"
        );

        int? picked = await PickAsync(
            MediaTypes.AnimeMediaType,
            "Kaede Botan, Yoeru Sugata wa Yuri no Hana",
            Show(3, "Botan Kaede Fully Blossoms When Drunk", new(2026, 4, 11), Animation)
        );

        picked.Should().Be(3);
    }

    [Fact]
    public async Task A_show_without_a_name_like_the_file_is_still_refused()
    {
        ScriptOtherNames("tv", 4, "Something Else Entirely");

        (
            await PickAsync(
                MediaTypes.AnimeMediaType,
                "Harbor Lights",
                Show(4, "Zebra Quarry", new(2020, 1, 1), Animation)
            )
        )
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task A_name_that_already_fits_asks_for_nothing_more()
    {
        await PickAsync(
            MediaTypes.TvMediaType,
            "Harbor Lights",
            Show(1, "Harbor Lights", new(2020, 1, 1), Drama)
        );

        Handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_movie_under_another_name_is_found_too()
    {
        ScriptOtherNames("movie", 5, "Minato no Akari");
        TmdbMovie[] results =
        [
            new()
            {
                Id = 5,
                Title = "Harbor Lights",
                OriginalTitle = "港の灯",
                ReleaseDate = new(2020, 1, 1),
            },
        ];

        TmdbMovie? picked = await TmdbTitlePicker.PickMovieAsync(
            results,
            "Minato no Akari",
            year: null
        );

        picked.Should().NotBeNull();
        picked!.Id.Should().Be(5);
    }
}
