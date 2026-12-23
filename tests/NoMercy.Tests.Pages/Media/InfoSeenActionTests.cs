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

using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The watched button of the info page: who gets it, what it shows and what it sends.</summary>
[Trait("Category", "MediaPages")]
public sealed class InfoSeenActionTests : IDisposable
{
    private const int SeenFilmId = 701;
    private const int NewFilmId = 702;
    private const int SeenShowId = 2001;
    private const int HalfSeenShowId = 2002;
    private const int NewShowId = 2003;
    private const string MovieKind = MediaTypes.MovieMediaType;
    private const string TvKind = MediaTypes.TvMediaType;

    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000071");

    private readonly BudgetDatabase _database = new(movies: 0, shows: 3, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, SeenFilmId, "Seen Film", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, NewFilmId, "New Film", BudgetDatabase.FilmsId);
        context.Users.Add(
            new()
            {
                Id = Other,
                Name = "Other Viewer",
                Email = "other@example.com",
                Allowed = true,
            }
        );
        // Both episodes of the half seen show have a file; one of them was watched.
        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                EpisodeId = HalfSeenShowId * 10 + 1,
                Folder = "/s",
                HostFolder = "/s",
                Filename = "second.mkv",
                Languages = "en",
                Quality = "1080p",
                Share = "s",
            }
        );
        context.WatchHistory.AddRange(
            new()
            {
                UserId = BudgetDatabase.Caller,
                VideoFileId = Ulid.NewUlid(),
                Type = MovieKind,
                MovieId = SeenFilmId,
            },
            new()
            {
                UserId = Other,
                VideoFileId = Ulid.NewUlid(),
                Type = MovieKind,
                MovieId = NewFilmId,
            },
            Watched(SeenShowId),
            Watched(HalfSeenShowId)
        );
    }

    private static NoMercy.Database.Models.Users.WatchHistory Watched(int showId) =>
        new()
        {
            UserId = BudgetDatabase.Caller,
            VideoFileId = Ulid.NewUlid(),
            Type = TvKind,
            TvId = showId,
            EpisodeId = showId * 10,
        };

    private async Task<UiAction?> Seen(
        string kind,
        int id,
        Screen screen = Screen.Desktop,
        string right = MediaPermissionKeys.HistoryWrite
    )
    {
        NMInfoHero? hero = await InfoPages
            .On(_database, screen, rights: right)
            .InfoHero(kind, id.ToString());

        return hero!.Actions!.SingleOrDefault(action => action.Id == "seen");
    }

    [Theory]
    [InlineData(MovieKind, SeenFilmId, true)]
    [InlineData(MovieKind, NewFilmId, false)]
    [InlineData(TvKind, SeenShowId, true)]
    [InlineData(TvKind, HalfSeenShowId, false)]
    [InlineData(TvKind, NewShowId, false)]
    public async Task Seen_IsOn_WhenTheViewerFinishedAllThatCanPlay(
        string kind,
        int id,
        bool isWatched
    ) => Assert.Equal(isWatched, (await Seen(kind, id))!.IsOn);

    [Fact]
    public async Task Seen_AddsTheTitleToTheHistoryAndTakesItOutAgain()
    {
        UiAction seen = (await Seen(MovieKind, NewFilmId))!;
        Dictionary<string, string> title = new() { ["id"] = "702", ["type"] = "movie" };

        Assert.Equal("components.cards.mark_as_watched", seen.Title!.Key);
        Assert.Equal(("POST", "/userData/seen"), (seen.Action.Method, seen.Action.Target));
        Assert.Equal(title, seen.Action.Body);
        Assert.Equal(("DELETE", "/userData/seen"), (seen.Undo!.Method, seen.Undo.Target));
        Assert.Equal(title, seen.Undo.Body);
    }

    [Fact]
    public async Task Seen_ForAViewerWhoMayNotWriteTheHistory_IsLeftOut() =>
        Assert.Null(await Seen(MovieKind, NewFilmId, right: MediaPermissionKeys.LibraryManage));

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tv)]
    public async Task Seen_OnAScreenThatHasNoSuchButtonToday_IsLeftOut(Screen screen) =>
        Assert.Null(await Seen(MovieKind, NewFilmId, screen));
}
