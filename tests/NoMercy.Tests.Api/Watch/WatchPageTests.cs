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

using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Segments;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using NoMercy.Tests.Api.Media;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using KitPlayerSetup = NoMercy.Kit.PlayerSetup;

namespace NoMercy.Tests.Api.Watch;

/// <summary>The watch page: one player host node that carries the setup (SPEC 12.2, 12.3).</summary>
[Trait("Category", "Player")]
public class WatchPageTests : IDisposable
{
    private readonly BudgetDatabase _database = new(movies: 2, shows: 1);

    public WatchPageTests()
    {
        using MediaContext context = _database.CreateDbContext();
        context.ContentSegments.Add(
            new()
            {
                MovieId = 1001,
                SegmentType = ContentSegmentType.Intro,
                StartSeconds = 10,
                EndSeconds = 60,
            }
        );
        context.Specials.Add(
            new()
            {
                Id = SpecialId,
                Title = "Made up special",
                Items = [new() { MovieId = 1001, Order = 1 }],
            }
        );
        context.SaveChanges();
    }

    private static readonly Ulid SpecialId = Ulid.Parse("01JZ0000000000000000000A01");

    private WatchPageController Page()
    {
        ServiceCollection services = new();
        services.AddSingleton(
            new ClientInfo(
                new(BudgetDatabase.Caller.ToString(), new HashSet<string>()),
                new(Screen.Desktop, Input.Pointer, new HashSet<string>()),
                "en",
                "US"
            )
        );

        return new(
            new NoMercy.Database.Queries.Watch.WatchPlaylistQueries(_database),
            new ProgressQueries(_database.Viewing()),
            new WatchResumeSettings(
                Moq.Mock.Of<NoMercyQueue.Core.Interfaces.IConfigurationStore>()
            ),
            new NoMercy.Database.Queries.Overview.OverviewQueries(_database.Viewing()),
            new NoMercy.Database.Viewers.Viewer(BudgetDatabase.Caller, "en", "US")
        )
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                },
            },
        };
    }

    // Today's playlist of a show marks the episode played last; the page names that episode and its second.
    [Fact]
    public async Task A_show_the_user_stopped_in_names_the_episode_and_its_second()
    {
        using (MediaContext context = _database.CreateDbContext())
        {
            context.UserData.Add(
                new()
                {
                    UserId = LibrariesGoldenTests.Caller,
                    VideoFileId = context.VideoFiles.Single(file => file.EpisodeId == 20010).Id,
                    Type = "tv",
                    Time = 300,
                    LastPlayedDate = "2026-12-09T10:00:00.0000000Z",
                }
            );
            context.SaveChanges();
        }

        NMPlayerHost host = (await Page().Player("tv", "2001"))!;

        Assert.Equal(new PlayerItem("tv", "2001", "20010"), host.Item);
        Assert.Equal(300, host.StartAtS);
        Assert.Contains(
            "\"item\":{\"type\":\"tv\",\"id\":\"2001\",\"start\":\"20010\"}",
            NoMercy.Rune.Engine.RuneJson.Write(host)
        );
    }

    // The kit host carries the setup as data; the page fills it with the server's PlayerSetup.
    private async Task<KitPlayerSetup> Setup(string type, string id) =>
        Assert.IsType<KitPlayerSetup>((await Page().Player(type, id))!.Setup);

    private async Task<IReadOnlyList<PlayerPlugin>> Plugins(string type, string id) =>
        (await Setup(type, id)).Plugins ?? [];

    [Fact]
    public async Task The_host_names_the_title_as_an_item_and_plays_it_fullscreen_from_the_start()
    {
        NMPlayerHost host = (await Page().Player("movie", "1001"))!;

        Assert.Equal("video", host.Kind);
        Assert.Equal(new PlayerItem("movie", "1001"), host.Item);
        Assert.Contains(
            "\"item\":{\"type\":\"movie\",\"id\":\"1001\"}",
            NoMercy.Rune.Engine.RuneJson.Write(host)
        );
        Assert.Equal(0, host.StartAtS);
        Assert.Equal("fullscreen", host.Mode);
        Assert.True(host.Autoplay);
    }

    private void Played(Guid user, int movieId, int seconds, string playedAt)
    {
        using MediaContext context = _database.CreateDbContext();
        context.UserData.Add(
            new()
            {
                UserId = user,
                MovieId = movieId,
                VideoFileId = Ulid.NewUlid(),
                Type = "movie",
                Time = seconds,
                LastPlayedDate = playedAt,
            }
        );
        context.SaveChanges();
    }

    [Fact]
    public async Task A_movie_the_user_stopped_in_starts_where_the_user_stopped()
    {
        Guid someoneElse = Guid.Parse("00000000-0000-4000-8000-000000000002");
        Played(
            LibrariesGoldenTests.Caller,
            1001,
            seconds: 120,
            playedAt: "2026-12-01T10:00:00.0000000Z"
        );
        Played(
            LibrariesGoldenTests.Caller,
            1001,
            seconds: 426,
            playedAt: "2026-12-09T10:00:00.0000000Z"
        );
        Played(someoneElse, 1001, seconds: 3000, playedAt: "2026-12-10T10:00:00.0000000Z");

        NMPlayerHost stopped = (await Page().Player("movie", "1001"))!;
        NMPlayerHost neverPlayed = (await Page().Player("movie", "1002"))!;

        Assert.Equal(426, stopped.StartAtS);
        Assert.Contains("\"start_at_s\":426", NoMercy.Rune.Engine.RuneJson.Write(stopped));
        Assert.Equal(0, neverPlayed.StartAtS);
    }

    [Fact]
    public async Task The_wire_carries_item_and_start_at_s_by_their_spec_names_and_no_playlist()
    {
        NMPlayerHost host = (await Page().Player("movie", "1001"))!;

        string wire = NoMercy.Rune.Engine.RuneJson.Write(host);

        Assert.Contains("\"item\":{\"type\":\"movie\",\"id\":\"1001\"}", wire);
        Assert.Contains("\"start_at_s\":0", wire);
        Assert.DoesNotContain("playlist", wire);
    }

    [Fact]
    public async Task A_title_with_and_without_markers_gets_segment_skip()
    {
        KitPlayerSetup marked = await Setup("movie", "1001");
        IReadOnlyList<PlayerPlugin> plain = await Plugins("movie", "1002");

        Assert.Equal("default-video", marked.Name);
        Assert.Contains(marked.Plugins ?? [], plugin => plugin.Id == "segment-skip");
        Assert.Contains(plain, plugin => plugin.Id == "segment-skip");
    }

    private void SeasonWithTwoPlayableEpisodes()
    {
        using MediaContext context = _database.CreateDbContext();
        context.Seasons.Add(
            new()
            {
                Id = 21,
                TvId = 2001,
                SeasonNumber = 1,
            }
        );
        foreach (Episode episode in context.Episodes.Where(one => one.TvId == 2001))
            episode.SeasonId = 21;
        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                EpisodeId = 20011,
                Folder = "/s",
                HostFolder = "/s",
                Filename = "s-two.mkv",
                Languages = "en",
                Quality = "1080p",
                Duration = "00:20:00",
                Share = "s",
            }
        );
        context.SaveChanges();
    }

    private void PlayedEpisode(int episodeId, int seconds, string playedAt)
    {
        using MediaContext context = _database.CreateDbContext();
        context.UserData.Add(
            new()
            {
                UserId = BudgetDatabase.Caller,
                VideoFileId = context.VideoFiles.Single(file => file.EpisodeId == episodeId).Id,
                Type = "tv",
                Time = seconds,
                LastPlayedDate = playedAt,
            }
        );
        context.SaveChanges();
    }

    [Fact]
    public async Task A_named_episode_starts_where_the_user_stopped_in_it_not_only_the_last_one_played()
    {
        SeasonWithTwoPlayableEpisodes();
        PlayedEpisode(20010, seconds: 191, playedAt: "2026-12-08T10:00:00.0000000Z");
        PlayedEpisode(20011, seconds: 336, playedAt: "2026-12-09T10:00:00.0000000Z");

        NMPlayerHost named = (await Page().Player("tv", "2001", season: 1, episode: 1))!;

        Assert.Equal(new PlayerItem("tv", "2001", "20010"), named.Item);
        Assert.Equal(191, named.StartAtS);
    }

    [Fact]
    public async Task A_named_episode_the_user_finished_starts_again()
    {
        SeasonWithTwoPlayableEpisodes();
        PlayedEpisode(20011, seconds: 1190, playedAt: "2026-12-08T10:00:00.0000000Z");

        NMPlayerHost named = (await Page().Player("tv", "2001", season: 1, episode: 2))!;

        Assert.Equal(new PlayerItem("tv", "2001", "20011"), named.Item);
        Assert.Equal(0, named.StartAtS);
    }

    [Fact]
    public async Task A_named_season_and_episode_is_the_start_item()
    {
        SeasonWithTwoPlayableEpisodes();

        NMPlayerHost named = (await Page().Player("tv", "2001", season: 1, episode: 2))!;
        NMPlayerHost unknown = (await Page().Player("tv", "2001", season: 1, episode: 7))!;

        Assert.Equal(new PlayerItem("tv", "2001", "20011"), named.Item);
        Assert.Equal(0, named.StartAtS);
        Assert.Equal((await Page().Player("tv", "2001"))!.Item, unknown.Item);
    }

    [Fact]
    public async Task A_collection_and_a_special_keep_segment_skip_as_today()
    {
        IReadOnlyList<PlayerPlugin> collection = await Plugins("collection", "10");
        IReadOnlyList<PlayerPlugin> special = await Plugins("specials", SpecialId.ToString());

        Assert.Contains(collection, plugin => plugin.Id == "segment-skip");
        Assert.Contains(special, plugin => plugin.Id == "segment-skip");
    }

    [Fact]
    public async Task An_unknown_kind_or_id_gets_no_host()
    {
        Assert.Null(await Page().Player("book", "1"));
        Assert.Null(await Page().Player("movie", "abc"));
    }

    [Fact]
    public void The_watch_route_names_the_four_title_types_and_no_other()
    {
        string route = typeof(WatchPageController).GetCustomAttribute<PageAttribute>()!.Route;

        Assert.Equal("pages/{type:regex(^(movie|tv|collection|specials)$)}/{id}/watch", route);
    }

    public void Dispose()
    {
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
