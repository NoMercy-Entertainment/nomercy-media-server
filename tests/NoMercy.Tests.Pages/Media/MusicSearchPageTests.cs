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

using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The music rows of the search page hold the artists, albums and tracks the old music search matches by name.</summary>
[Trait("Category", "MediaPages")]
public class MusicSearchPageTests
{
    private const string Query = "a";

    private static readonly BudgetDatabase Database = GridPageDatabases.Music;

    private static readonly MusicRepository Today = new(Database, _ => Task.FromResult(false));

    private static SearchPageController Page() =>
        new(new TitleSearchQueries(Database.Viewing()), new MusicSearchQueries(Database))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    private static List<string> Ids(NMCarousel? row) =>
        [
            .. (
                row?.Items.Select(item =>
                    Cards(item).Link![(Cards(item).Link!.LastIndexOf('/') + 1)..].ToLowerInvariant()
                )
                ?? []
            ).Order(),
        ];

    private static NMMusicCard Cards(ComponentData item) => Assert.IsType<NMMusicCard>(item.Props);

    private static List<string> Sorted(IEnumerable<Guid> ids) =>
        [.. ids.Select(id => id.ToString().ToLowerInvariant()).Order()];

    [Fact]
    public async Task Artists_AreTheArtistsOfTodaysSearchWithAMatchingName()
    {
        List<Guid> today = await Today.SearchArtistIdsAsync(Query, BudgetDatabase.Caller);

        Assert.Equal(3, today.Count);
        Assert.Equal(Sorted(today), Ids(await Page().Artists(Query)));
    }

    [Fact]
    public async Task Albums_AreTheAlbumsOfTodaysSearchWithAMatchingName()
    {
        List<Guid> today = await Today.SearchAlbumIdsAsync(Query, BudgetDatabase.Caller);

        Assert.Equal(3, today.Count);
        Assert.Equal(Sorted(today), Ids(await Page().Albums(Query)));
    }

    [Fact]
    public async Task Tracks_AreTheTracksOfTodaysSearchAndLeaveOutALibraryTheCallerCannotSee()
    {
        List<Guid> today = await Today.SearchTrackIdsAsync(Query, BudgetDatabase.Caller);

        Assert.Single(today);
        NMCarousel? row = await Page().Tracks(Query);

        Assert.Equal(["Playable"], row?.Items.Select(item => Cards(item).Title?.Key));
    }

    [Fact]
    public void ATrack_CarriesTheColorsOfItsCover()
    {
        MusicTrackRow row = new(
            Guid.Empty,
            "Made-up",
            "/made-up.jpg",
            """{"cover":{"primary":"rgb(1, 2, 3)"}}""",
            null,
            null
        );

        Assert.Equal("rgb(1, 2, 3)", MusicSearchCards.Track(row).ColorPalette?.Cover?.Primary);
        Assert.Null(MusicSearchCards.Track(row with { ColorPalette = null }).ColorPalette);
    }

    [Fact]
    public async Task ANameNothingMatches_HoldsNoRows()
    {
        Assert.Null(await Page().Artists("qqq"));
        Assert.Null(await Page().Albums("qqq"));
        Assert.Null(await Page().Tracks("qqq"));
    }
}
