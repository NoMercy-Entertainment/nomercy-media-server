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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieFileLibrary;
using NoMercy.Database;
using NoMercy.Database.Models.TvShows;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Files.Parsing.Adapters;
using NoMercy.NmSystem.Domain;
using NoMercy.Providers.Helpers;
using NoMercy.Providers.TMDB.Models.Shared;
using NoMercy.Tests.Common.Providers;

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// TMDB keeps some shows in one long season while every release splits them:
/// 24 + 23 + 12 episodes are S01E01 to S01E59 there, and the files say S02E01
/// and S03E01. Those files must land on numbers 25 and 48.
/// </summary>
[Collection("HttpClientProvider")]
public class SeasonsOfAOneSeasonShowTests : ProviderHttpHarness
{
    private const int ShowId = 771002;
    private const int TvdbId = 78921;
    private const string ShowName = "One Long Season";

    private static readonly int[] SeasonSizes = [24, 23, 12];
    private static readonly DateOnly[] SeasonStarts =
    [
        new(2020, 10, 3),
        new(2023, 7, 6),
        new(2026, 1, 9),
    ];

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;

    public SeasonsOfAOneSeasonShowTests()
        : base("TMDB", "TVDB", "TvdbLogin")
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand foreignKeysOff = _connection.CreateCommand())
        {
            foreignKeysOff.CommandText = "PRAGMA foreign_keys = OFF;";
            foreignKeysOff.ExecuteNonQuery();
        }

        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using MediaContext context = new(_options);
        context.Database.EnsureCreated();

        Handler.WhenGet(
            "/search/tv",
            MockResponse.Json(
                HttpStatusCode.OK,
                $$"""
                {"page":1,"total_pages":1,"total_results":1,"results":[
                  {"id":{{ShowId}},"name":"{{ShowName}}","first_air_date":"2020-10-03"}
                ]}
                """
            )
        );
    }

    public override void Dispose()
    {
        _connection.Dispose();
        base.Dispose();
        HttpClientProvider.Initialize(new TmdbMockHttpClientFactory());
        GC.SuppressFinalize(this);
    }

    /// <summary>Every episode with its place in the long season and its real season.</summary>
    private static IEnumerable<(int Flat, int Season, int Number, DateOnly Aired)> Run()
    {
        int flat = 0;
        for (int season = 0; season < SeasonSizes.Length; season++)
        {
            for (int number = 1; number <= SeasonSizes[season]; number++)
                yield return (
                    ++flat,
                    season + 1,
                    number,
                    // The first two episodes of the last season aired on one day.
                    season == 2
                    && number == 2
                        ? SeasonStarts[season]
                        : SeasonStarts[season].AddDays(7 * (number - 1))
                );
        }
    }

    private void SeedTheShow(int? tvdbId = null, int shiftAirDatesByDays = 0)
    {
        using MediaContext context = new(_options);
        context.Tvs.Add(
            new()
            {
                Id = ShowId,
                Title = ShowName,
                TvdbId = tvdbId,
            }
        );
        context.Seasons.Add(
            new()
            {
                Id = 1,
                TvId = ShowId,
                SeasonNumber = 1,
            }
        );
        foreach ((int flat, _, _, DateOnly aired) in Run())
            context.Episodes.Add(
                new()
                {
                    Id = 1000 + flat,
                    TvId = ShowId,
                    SeasonId = 1,
                    SeasonNumber = 1,
                    EpisodeNumber = flat,
                    Title = $"Number {flat}",
                    AirDate = aired
                        .AddDays(shiftAirDatesByDays)
                        .ToDateTime(new(2, 0), DateTimeKind.Utc),
                }
            );
        context.SaveChanges();
    }

    private void ScriptGroups(params (string Id, string Name, int Type, string Groups)[] orderings)
    {
        string list = string.Join(
            ",",
            orderings.Select(ordering =>
                $$"""
                {"id":"{{ordering.Id}}","name":"{{ordering.Name}}","order":1,"type":{{ordering.Type}},"episode_count":59,"group_count":4}
                """
            )
        );
        Handler.WhenGet(
            $"/tv/{ShowId}/episode_groups",
            MockResponse.Json(HttpStatusCode.OK, $$"""{"id":1,"results":[{{list}}]}""")
        );
        foreach ((string id, string name, int type, string groups) in orderings)
            Handler.WhenGet(
                $"/tv/episode_group/{id}",
                MockResponse.Json(
                    HttpStatusCode.OK,
                    $$"""
                    {"id":"{{id}}","name":"{{name}}","type":{{type}},"episode_count":59,"group_count":4,"description":"","groups":[{{groups}}]}
                    """
                )
            );
    }

    private static string Group(string name, int order, IEnumerable<(int Season, int Number)> items)
    {
        string episodes = string.Join(
            ",",
            items.Select(
                (item, position) =>
                    $$"""
                    {"id":{{1000
                        + item.Number}},"episode_number":{{item.Number}},"season_number":{{item.Season}},"name":"Number {{item.Number}}","overview":"","air_date":null,"order":{{position}}}
                    """
            )
        );
        return $$"""{"id":"g{{order}}","name":"{{name}}","order":{{order}},"locked":false,"episodes":[{{episodes}}]}""";
    }

    /// <summary>The seasons as TMDB users keep them: the specials are listed in the middle.</summary>
    private static string SeasonGroups() =>
        string.Join(
            ",",
            Group("Season 1", 1, FlatNumbersOfSeason(1)),
            Group("Season 2", 2, FlatNumbersOfSeason(2)),
            Group("Specials", 0, Enumerable.Range(1, 5).Select(number => (0, number))),
            Group("Season 3: Part 1", 3, FlatNumbersOfSeason(3))
        );

    private static string StoryArcs() =>
        string.Join(
            ",",
            Group("First Arc", 1, Enumerable.Range(1, 8).Select(number => (1, number))),
            Group("Second Arc", 2, Enumerable.Range(9, 5).Select(number => (1, number))),
            Group("Third Arc", 3, Enumerable.Range(14, 46).Select(number => (1, number)))
        );

    private static IEnumerable<(int Season, int Number)> FlatNumbersOfSeason(int season) =>
        Run().Where(episode => episode.Season == season).Select(episode => (1, episode.Flat));

    private void ScriptTvdb()
    {
        ((NoMercy.Setup.Server.ApiKeyStore)NoMercy.Setup.Server.ApiKeyStore.Current).TvdbKey =
            "test-tvdb-key";
        string expiresAt = DateTime.UtcNow.AddMonths(1).ToString("O");
        Handler.WhenPost(
            "login",
            MockResponse.Json(
                HttpStatusCode.OK,
                $$"""{"status":"success","data":{"token":"test-token","expiresAt":"{{expiresAt}}"} }"""
            )
        );
        string episodes = string.Join(
            ",",
            Run()
                .Select(episode =>
                    $$"""
                    {"id":{{5000
                        + episode.Flat}},"seriesId":{{TvdbId}},"number":{{episode.Number}},"seasonNumber":{{episode.Season}},"name":"Number {{episode.Flat}}","aired":"{{episode.Aired:yyyy-MM-dd}}"}
                    """
                )
        );
        Handler.WhenGet(
            $"/series/{TvdbId}/episodes/official",
            MockResponse.Json(
                HttpStatusCode.OK,
                $$"""{"status":"success","data":{"series":null,"episodes":[{{episodes}}]} }"""
            )
        );
    }

    private async Task<MovieOrEpisode?> IdentifyAsync(int season, int episode, string tail = "")
    {
        await using MediaContext context = new(_options);
        MediaIdentificationService service = new(
            context,
            new ServiceCollection()
                .BuildServiceProvider()
                .GetRequiredService<IServiceScopeFactory>()
        );
        MovieFile parsed = new($"/downloads/{ShowName} - S{season:D2}E{episode:D2}{tail}.mkv")
        {
            Title = ShowName,
            Season = season,
            Episode = episode,
            IsSeries = true,
            IsSuccess = true,
        };
        (MovieOrEpisode match, string? imdbId)? result = await service.IdentifyAsync(
            parsed,
            MediaTypes.AnimeMediaType,
            duration: null,
            overrideTmdbId: null,
            seasonExplicit: true
        );
        return result?.match;
    }

    [Theory]
    [InlineData(2, 1, 25)]
    [InlineData(2, 23, 47)]
    [InlineData(3, 1, 48)]
    [InlineData(3, 12, 59)]
    public async Task A_season_file_lands_on_its_place_in_the_season_grouping(
        int season,
        int episode,
        int expected
    )
    {
        SeedTheShow();
        ScriptGroups(
            ("grp-arcs", "Story Arcs", 5, StoryArcs()),
            ("grp-s", "Seasons", 6, SeasonGroups())
        );

        MovieOrEpisode? match = await IdentifyAsync(season, episode);

        match.Should().NotBeNull();
        match!.SeasonNumber.Should().Be(1);
        match.EpisodeNumber.Should().Be(expected);
    }

    [Theory]
    [InlineData(2, 1, 25)]
    [InlineData(3, 1, 48)]
    [InlineData(3, 2, 49)]
    [InlineData(3, 12, 59)]
    public async Task A_season_file_lands_on_its_place_by_the_other_catalog(
        int season,
        int episode,
        int expected
    )
    {
        SeedTheShow(TvdbId);
        ScriptTvdb();

        MovieOrEpisode? match = await IdentifyAsync(season, episode);

        match.Should().NotBeNull();
        match!.SeasonNumber.Should().Be(1);
        match.EpisodeNumber.Should().Be(expected);
    }

    [Fact]
    public async Task A_place_whose_air_date_disagrees_is_no_match()
    {
        SeedTheShow(TvdbId, shiftAirDatesByDays: 30);
        ScriptTvdb();

        (await IdentifyAsync(3, 1)).Should().BeNull();
    }

    /// <summary>TMDB announced number 48 as "Episode 48" and later replaced it under a new id.</summary>
    [Theory]
    [InlineData("Number 48", 1048)]
    [InlineData("Locusts", 2048)]
    public async Task An_announced_episode_without_a_title_does_not_rule_the_file_out(
        string secondTitle,
        int secondId
    )
    {
        SeedTheShow(TvdbId);
        ScriptTvdb();
        await using (MediaContext context = new(_options))
        {
            Episode announced = await context.Episodes.SingleAsync(e => e.Id == 1048);
            announced.Title = "Episode 48";
            if (secondId != announced.Id)
                context.Episodes.Add(
                    new()
                    {
                        Id = secondId,
                        TvId = ShowId,
                        SeasonId = 1,
                        SeasonNumber = 1,
                        EpisodeNumber = 48,
                        Title = secondTitle,
                        AirDate = announced.AirDate,
                    }
                );
            await context.SaveChangesAsync();
        }

        MovieOrEpisode? match = await IdentifyAsync(3, 1, ".Locusts.1080p.WEB-DL");

        match.Should().NotBeNull();
        ((int)match!.Id).Should().Be(secondId);
    }

    [Fact]
    public async Task Adding_files_of_a_show_that_is_not_held_names_the_same_episode_as_the_list()
    {
        ScriptGroups(("grp-s", "Seasons", 6, SeasonGroups()));
        Handler.WhenGet(
            $"/tv/{ShowId}/season/1/episode/48",
            MockResponse.Json(
                HttpStatusCode.OK,
                """{"id":1048,"name":"Number 48","overview":"","season_number":1,"episode_number":48,"air_date":"2026-01-09"}"""
            )
        );

        (int ShowId, int Season, int Episode)? located = await UnheldShowLocator.LocateAsync(
            new FilenameParserPipeline([new SeasonEpisodeAdapter(), new MovieDetectorAdapter()]),
            $"/downloads/{ShowName}/{ShowName} - S03E01.mkv",
            MediaTypes.AnimeMediaType
        );

        located.Should().Be((ShowId, 1, 48));
    }

    [Fact]
    public async Task Story_arcs_are_not_seasons()
    {
        SeedTheShow();
        ScriptGroups(("grp-arcs", "Story Arcs", 5, StoryArcs()));

        (await IdentifyAsync(2, 1)).Should().BeNull();
    }

    [Theory]
    [InlineData(2, 24)]
    [InlineData(4, 1)]
    public async Task A_number_past_the_real_seasons_is_no_match(int season, int episode)
    {
        SeedTheShow();
        ScriptGroups(("grp-s", "Seasons", 6, SeasonGroups()));

        (await IdentifyAsync(season, episode)).Should().BeNull();
    }

    [Fact]
    public async Task A_show_that_is_not_added_yet_is_listed_the_same_way_and_nothing_is_saved()
    {
        ScriptGroups(("grp-s", "Seasons", 6, SeasonGroups()));
        Handler.WhenGet(
            $"/tv/{ShowId}/season/1/episode/48",
            MockResponse.Json(
                HttpStatusCode.OK,
                """{"id":1048,"name":"Number 48","overview":"","season_number":1,"episode_number":48,"air_date":"2026-01-09"}"""
            )
        );

        MovieOrEpisode? match = await IdentifyAsync(3, 1);

        match.Should().NotBeNull();
        match!.EpisodeNumber.Should().Be(48);
        await using MediaContext context = new(_options);
        (await context.Episodes.CountAsync()).Should().Be(0);
    }
}
