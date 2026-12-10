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

using NoMercy.Api.Components.Player;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;
using NoMercy.Rune;
using NoMercy.Tests.Api.Media;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Api.Watch;

/// <summary>The watch page: one player host node that carries the setup (SPEC 12.2, 12.3).</summary>
[Trait("Category", "Player")]
public class WatchPageTests : IDisposable
{
    private readonly BudgetDatabase _database = new(movies: 2, shows: 1);

    public WatchPageTests()
    {
        using MediaContext context = _database.CreateDbContext();
        context.ContentSegments.Add(new() { MovieId = 1001, SegmentType = ContentSegmentType.Intro, StartSeconds = 10, EndSeconds = 60 });
        context.SaveChanges();
    }

    private WatchPageController Page(Screen screen = Screen.Desktop) =>
        new(new SegmentQueries(_database)) { ControllerContext = LibrariesPageSlotTests.ContextFor(screen) };

    [Fact]
    public async Task The_host_plays_the_title_from_its_playlist_fullscreen()
    {
        NMPlayerHost host = (await Page().Player("movie", "1001"))!;

        Assert.Equal("video", host.Kind);
        Assert.Equal("/movie/1001/watch", host.Playlist);
        Assert.Equal("fullscreen", host.Mode);
        Assert.True(host.Autoplay);
    }

    [Fact]
    public async Task A_title_with_markers_gets_segment_skip_and_one_without_does_not()
    {
        PlayerSetup marked = (await Page().Player("movie", "1001"))!.Setup!;
        PlayerSetup plain = (await Page().Player("movie", "1002"))!.Setup!;

        Assert.Equal("default-video", marked.Name);
        Assert.Contains(marked.Plugins, plugin => plugin.Id == "segment-skip");
        Assert.DoesNotContain(plain.Plugins, plugin => plugin.Id == "segment-skip");
    }

    [Fact]
    public async Task A_collection_and_a_special_keep_segment_skip_as_today()
    {
        PlayerSetup collection = (await Page().Player("collection", "10"))!.Setup!;
        PlayerSetup special = (await Page().Player("specials", "01JZ0000000000000000000009"))!.Setup!;

        Assert.Contains(collection.Plugins, plugin => plugin.Id == "segment-skip");
        Assert.Contains(special.Plugins, plugin => plugin.Id == "segment-skip");
    }

    [Fact]
    public async Task An_unknown_kind_or_id_gets_no_host()
    {
        Assert.Null(await Page().Player("book", "1"));
        Assert.Null(await Page().Player("movie", "abc"));
    }

    public void Dispose()
    {
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
