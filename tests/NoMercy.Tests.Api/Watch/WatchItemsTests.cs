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
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Specials;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Queries.Watch;
using NoMercy.Pages.Media.Watch;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using Xunit.Abstractions;

namespace NoMercy.Tests.Api.Watch;

/// <summary>The light playlist call of the watch page, on a made-up show of 300 episodes.</summary>
[Trait("Category", "Player")]
public class WatchItemsTests : IDisposable
{
    private const int LongShow = 3000;
    private const int FirstEpisode = 30001;
    private const int Extra = 30900;
    private const int Saga = 10;

    private static readonly Ulid Marathon = Ulid.Parse("01JZ0000000000000000000B01");

    private readonly ITestOutputHelper _output;
    private readonly BudgetDatabase _database = new(movies: 3, shows: 1, extra: Seed);

    public WatchItemsTests(ITestOutputHelper output) => _output = output;

    private static void Seed(MediaContext context)
    {
        context.Tvs.Add(
            new()
            {
                Id = LongShow,
                Title = "Long Made Up Show",
                TitleSort = "long made up show",
                LibraryId = BudgetDatabase.FilmsId,
            }
        );
        context.LibraryTv.Add(new(BudgetDatabase.FilmsId, LongShow));
        context.Seasons.Add(
            new()
            {
                Id = 31,
                TvId = LongShow,
                SeasonNumber = 1,
            }
        );
        context.Seasons.Add(
            new()
            {
                Id = 30,
                TvId = LongShow,
                SeasonNumber = 0,
            }
        );
        for (int number = 1; number <= 299; number++)
            AddEpisode(context, FirstEpisode + number - 1, 31, 1, number);
        AddEpisode(context, Extra, 30, 0, 1);
        context.Collections.Add(
            new()
            {
                Id = Saga,
                Title = "Made Up Saga",
                LibraryId = BudgetDatabase.FilmsId,
            }
        );
        context.CollectionMovie.AddRange(new(Saga, 1001), new(Saga, 1002), new(Saga, 1003));
        context.Specials.Add(
            new()
            {
                Id = Marathon,
                Title = "Made Up Marathon",
                Items =
                [
                    new() { MovieId = 1002, Order = 1 },
                    new() { EpisodeId = FirstEpisode, Order = 2 },
                    new() { MovieId = 1001, Order = 3 },
                ],
            }
        );
        context.SaveChanges();
        // The column holds a JSON list; the shared seed writes a bare word.
        foreach (VideoFile file in context.VideoFiles)
            file.Languages = "[\"eng\"]";
    }

    private static void AddEpisode(
        MediaContext context,
        int id,
        int seasonId,
        int season,
        int number
    )
    {
        context.Episodes.Add(
            new()
            {
                Id = id,
                TvId = LongShow,
                SeasonId = seasonId,
                SeasonNumber = season,
                EpisodeNumber = number,
                Title = $"Part {number}",
            }
        );
        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                EpisodeId = id,
                Folder = "/l",
                HostFolder = "/l",
                Filename = $"l-{id}.mkv",
                Languages = "[\"eng\"]",
                Subtitles =
                    "[{\"language\":\"eng\",\"type\":\"full\",\"ext\":\"ass\"},{\"language\":\"eng\",\"type\":\"sign\",\"ext\":\"ass\"}]",
                Quality = "1080p",
                Share = "l",
            }
        );
    }

    private WatchItemsController Controller(Guid user)
    {
        WatchItemsService service = new(
            new WatchPlaylistQueries(_database),
            new ProgressQueries(_database.Viewing()),
            new WatchResumeSettings(
                Moq.Mock.Of<NoMercyQueue.Core.Interfaces.IConfigurationStore>()
            ),
            new WatchItemsSettings(Moq.Mock.Of<NoMercyQueue.Core.Interfaces.IConfigurationStore>())
        );
        Moq.Mock<IMediaAuthorizationPolicy> policy = new();
        policy
            .Setup(rights =>
                rights.Holds(Moq.It.IsAny<ClaimsPrincipal>(), MediaPermissionKeys.MediaRead)
            )
            .Returns(user == BudgetDatabase.Caller);
        DefaultHttpContext http = new()
        {
            RequestServices = new ServiceCollection()
                .AddSingleton(policy.Object)
                .BuildServiceProvider(),
            User = new(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString())], "test")
            ),
        };

        return new(service) { ControllerContext = new() { HttpContext = http } };
    }

    private async Task<WatchItemsResponseDto> Part(
        string type,
        string id,
        int? start = null,
        string? cursor = null
    )
    {
        IActionResult result = await Controller(BudgetDatabase.Caller)
            .Items(type, id, start, cursor);

        return (WatchItemsResponseDto)result.Should().BeOfType<OkObjectResult>().Subject.Value!;
    }

    private static int[] Ids(WatchItemsResponseDto part) => [.. part.Data.Select(item => item.Id)];

    private static int Status(IActionResult result) =>
        ((ObjectResult)result).StatusCode.GetValueOrDefault();

    [Fact]
    public async Task Items_WithStart_AnswersThatItemAndItsNeighbors()
    {
        WatchItemsResponseDto part = await Part("tv", "3000", start: FirstEpisode + 99);

        part.Total.Should().Be(300);
        Ids(part).Should().Equal(Enumerable.Range(FirstEpisode + 89, 20));
        part.StartIndex.Should().Be(10);
    }

    [Fact]
    public async Task Items_FollowingBothCursors_ReadsEveryItemOnceExtrasLast()
    {
        WatchItemsResponseDto first = await Part("tv", "3000", start: FirstEpisode + 4);
        List<int> ids = [.. Ids(first)];
        for (string? next = first.NextCursor; next is not null; )
        {
            WatchItemsResponseDto part = await Part("tv", "3000", cursor: next);
            ids.AddRange(Ids(part));
            next = part.NextCursor;
        }

        first.PreviousCursor.Should().BeNull();
        ids.Should()
            .Equal([
                .. Enumerable.Range(FirstEpisode, 299),
                Extra,
            ]);
    }

    [Fact]
    public async Task Items_PreviousCursor_AnswersTheItemsBeforeThePart()
    {
        WatchItemsResponseDto first = await Part("tv", "3000", start: FirstEpisode + 24);

        WatchItemsResponseDto before = await Part("tv", "3000", cursor: first.PreviousCursor);

        Ids(before).Should().Equal(Enumerable.Range(FirstEpisode, 14));
        before.PreviousCursor.Should().BeNull();
        before.StartIndex.Should().BeNull();
    }

    [Fact]
    public async Task Items_WithoutStart_CentersOnTheEpisodeTheUserStoppedIn()
    {
        using (MediaContext context = _database.CreateDbContext())
        {
            context.UserData.Add(
                new()
                {
                    UserId = BudgetDatabase.Caller,
                    VideoFileId = context
                        .VideoFiles.Single(file => file.EpisodeId == FirstEpisode + 149)
                        .Id,
                    Type = "tv",
                    Time = 30,
                    LastPlayedDate = "2026-12-09T10:00:00.0000000Z",
                }
            );
            context.SaveChanges();
        }

        WatchItemsResponseDto part = await Part("tv", "3000");

        part.Data[part.StartIndex!.Value].Id.Should().Be(FirstEpisode + 149);
    }

    [Fact]
    public async Task Items_OfAShow_AreTheSameAsTheOldPlaylistItems()
    {
        TvShowQueries old = new(_database);
        NoMercy.Database.Models.TvShows.Tv tv = (
            await old.GetPlaylistAsync(BudgetDatabase.Caller, LongShow, "en", "US")
        )!;
        VideoPlaylistResponseDto expected = VideoPlaylistResponseDto.TryCreate(
            tv.Seasons.Single(season => season.SeasonNumber == 1)
                .Episodes.Single(episode => episode.Id == FirstEpisode),
            "tv",
            LongShow,
            "US"
        )!;

        WatchItemsResponseDto part = await Part("tv", "3000", start: FirstEpisode);

        JsonConvert
            .SerializeObject(part.Data[0])
            .Should()
            .Be(JsonConvert.SerializeObject(expected));
    }

    [Fact]
    public async Task Items_OfACollectionAndASpecial_NumberThemAsTheOldCallDoes()
    {
        WatchItemsResponseDto saga = await Part("collection", "10", start: 1002);
        WatchItemsResponseDto marathon = await Part("specials", Marathon.ToString());

        Ids(saga).Should().Equal(1001, 1002, 1003);
        saga.Data.Select(item => item.Episode).Should().Equal(1, 2, 3);
        Ids(marathon).Should().Equal(1002, FirstEpisode, 1001);
        marathon.Data.Select(item => item.Episode).Should().Equal(0, 1, 2);
    }

    [Fact]
    public async Task Items_OfAnEpisodeWithSubtitles_NameEachSubtitleFile()
    {
        WatchItemsResponseDto part = await Part("tv", "3000", start: FirstEpisode);

        part.Data[0]
            .Tracks.Where(track => track.Kind == "subtitles")
            .Select(track => track.Label)
            .Should()
            .Equal("full", "sign");
    }

    [Fact]
    public async Task Items_OfAMovie_IsThatOneMovie()
    {
        MovieQueries old = new(_database);
        VideoPlaylistResponseDto expected = VideoPlaylistResponseDto.TryCreate(
            (await old.GetMoviePlaylistAsync(BudgetDatabase.Caller, 1001, "en", "US")).Single(),
            "movie",
            1001,
            "US"
        )!;

        WatchItemsResponseDto part = await Part("movie", "1001");

        part.Total.Should().Be(1);
        part.NextCursor.Should().BeNull();
        JsonConvert
            .SerializeObject(part.Data.Single())
            .Should()
            .Be(JsonConvert.SerializeObject(expected));
    }

    [Fact]
    public async Task Items_OfACollection_AreTheSameAsTheOldPlaylistItems()
    {
        CollectionQueries old = new(_database);
        Collection saga = (
            await old.GetCollectionPlaylistAsync(BudgetDatabase.Caller, Saga, "en", "US")
        )!;
        IEnumerable<VideoPlaylistResponseDto?> expected = saga.CollectionMovies.Select(
            (part, index) =>
                VideoPlaylistResponseDto.TryCreate(
                    part.Movie,
                    "collection",
                    Saga,
                    "US",
                    index + 1,
                    saga
                )
        );

        WatchItemsResponseDto part = await Part("collection", "10", start: 1001);

        JsonConvert.SerializeObject(part.Data).Should().Be(JsonConvert.SerializeObject(expected));
    }

    [Fact]
    public async Task Items_OfASpecial_AreTheSameAsTheOldPlaylistItems()
    {
        SpecialCatalogQueries old = new(_database);
        Special special = (
            await old.GetSpecialPlaylistAsync(BudgetDatabase.Caller, Marathon, "en", "US")
        )!;
        IEnumerable<VideoPlaylistResponseDto?> expected = special
            .Items.OrderBy(item => item.Order)
            .Select(
                (item, index) =>
                    item.EpisodeId switch
                    {
                        not null => VideoPlaylistResponseDto.TryCreate(
                            item.Episode!,
                            "specials",
                            Marathon,
                            "US",
                            index
                        ),
                        _ => VideoPlaylistResponseDto.TryCreate(
                            item.Movie!,
                            "specials",
                            Marathon,
                            "US",
                            index
                        ),
                    }
            );

        WatchItemsResponseDto part = await Part("specials", Marathon.ToString());

        JsonConvert.SerializeObject(part.Data).Should().Be(JsonConvert.SerializeObject(expected));
    }

    [Theory]
    [InlineData("movie", "9000")]
    [InlineData("movie", "abc")]
    [InlineData("tv", "4040")]
    [InlineData("collection", "4040")]
    [InlineData("specials", "01JZ0000000000000000000C01")]
    public async Task Items_OfATitleTheOldCallDoesNotFind_IsNotFound(string type, string id)
    {
        IActionResult result = await Controller(BudgetDatabase.Caller).Items(type, id);

        Status(result).Should().Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Items_OfALongShow_ReadsOnlyThePartInFewCommands()
    {
        _database.Budget.Clear();

        await Part("tv", "3000", start: FirstEpisode + 149);

        _output.WriteLine($"commands: {_database.Budget.Commands.Count}");
        _database.Budget.Commands.Count.Should().BeLessThanOrEqualTo(15);
    }

    public void Dispose()
    {
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
