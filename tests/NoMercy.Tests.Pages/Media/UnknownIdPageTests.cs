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

using Microsoft.AspNetCore.Routing;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Queries.Segments;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Music;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using GridGenrePage = NoMercy.Pages.Media.Grids.GenrePageController;
using MusicGenrePage = NoMercy.Pages.Media.Music.GenrePageController;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A page about a thing that does not exist is 404, as the old endpoint beside it answers; a thing that exists stays a page.</summary>
[Trait("Category", "MediaPages")]
public class UnknownIdPageTests
{
    private static readonly BudgetDatabase Video = MediaPageCatalog.Catalog;
    private static readonly BudgetDatabase Grids = GridPageCatalog.Catalog;
    private static readonly MusicDetailQueries Music = new(MusicDetailDatabases.Music);
    private const string NoSuchNumber = "9999999";

    private sealed record Case(
        string Name,
        Func<PageController> Page,
        string Known,
        string Unknown,
        string? Kind = null
    );

    private static readonly Case[] Cases =
    [
        new("movie", () => With(InfoPage()), "401", NoSuchNumber, MediaTypes.MovieMediaType),
        new("tv", () => With(InfoPage()), "2001", NoSuchNumber, MediaTypes.TvMediaType),
        new(
            "person",
            () => With(new PersonPageController(new PersonDetailQueries(Video.Viewing()))),
            "7101",
            NoSuchNumber
        ),
        new(
            "collection",
            () =>
                With(
                    new CollectionPageController(
                        new TitleListQueries(Grids.Viewing()),
                        new CollectionInfoQueries(Grids.Viewing())
                    )
                ),
            "601",
            NoSuchNumber
        ),
        new(
            "special",
            () =>
                With(
                    new SpecialPageController(
                        new TitleListQueries(Grids.Viewing()),
                        new OverviewQueries(Grids.Viewing())
                    )
                ),
            GridPageCatalog.SpecialId.ToString(),
            Ulid.NewUlid().ToString()
        ),
        new(
            "genre",
            () => With(new GridGenrePage(new TitleListQueries(Grids.Viewing()))),
            "28",
            NoSuchNumber
        ),
        new(
            "anime-theme",
            () => With(new AnimeThemePageController(new TitleListQueries(Grids.Viewing()))),
            "1",
            NoSuchNumber
        ),
        new(
            "anime-demographic",
            () => With(new AnimeDemographicPageController(new TitleListQueries(Grids.Viewing()))),
            "1",
            NoSuchNumber
        ),
        new(
            "anime-season",
            () => With(new AnimeSeasonPageController(new TitleListQueries(Grids.Viewing()))),
            "1",
            NoSuchNumber
        ),
        new(
            "list",
            () =>
                With(
                    new ListPageController(
                        new PlaylistItemQueries(PageDatabases.Libraries.Viewing())
                    )
                ),
            "00000000-0000-4000-8000-000000000101",
            Guid.NewGuid().ToString()
        ),
        new(
            "music-album",
            () => With(new AlbumPageController(Music)),
            MusicDetailDatabases.Sunrise.ToString(),
            Guid.NewGuid().ToString()
        ),
        new(
            "music-artist",
            () => With(new ArtistPageController(Music)),
            MusicDetailDatabases.MainArtist.ToString(),
            Guid.NewGuid().ToString()
        ),
        new(
            "music-playlist",
            () => With(new PlaylistPageController(Music)),
            MusicDetailDatabases.RoadMix.ToString(),
            Guid.NewGuid().ToString()
        ),
        new(
            "music-genre",
            () => With(new MusicGenrePage(Music)),
            MusicDetailDatabases.Rock.ToString(),
            Guid.NewGuid().ToString()
        ),
    ];

    public static TheoryData<string> Names => [.. Cases.Select(item => item.Name)];

    private static InfoPageController InfoPage() =>
        new(
            new InfoPageProvider(
                new TitleInfoQueries(Video.Viewing()),
                new TitleQueries(Video.Viewing()),
                new TitleHeadQueries(Video.Viewing()),
                new SeasonEpisodeQueries(Video.Viewing()),
                NoTmdb.Movies,
                NoTmdb.Shows,
                NoTmdb.Config
            )
        );

    // The route values of a case: the info page also has its kind in the route.
    private static (string Name, object Value)[] Route(Case item, string id) =>
        item.Kind switch
        {
            null => [("id", id)],
            { } kind => [("kind", kind), ("id", id)],
        };

    private static WatchPageController WatchPage() =>
        With(
            new WatchPageController(
                new SegmentQueries(Grids),
                new ProgressQueries(Grids.Viewing()),
                new WatchResumeSettings(
                    Moq.Mock.Of<NoMercyQueue.Core.Interfaces.IConfigurationStore>()
                ),
                new OverviewQueries(Grids.Viewing())
            )
        );

    private static T With<T>(T page)
        where T : PageController
    {
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop);

        return page;
    }

    // Renders the whole page as the engine does; a page about nothing stops with the engine's not-found.
    private static async Task<bool> IsMissing(
        PageController page,
        params (string Name, object Value)[] arguments
    )
    {
        page.HttpContext.Request.Path = "/api/v1/pages/probe";
        Dictionary<string, object?> values = arguments.ToDictionary(
            item => item.Name,
            item => (object?)item.Value
        );
        page.ControllerContext.RouteData = new(new RouteValueDictionary(values));
        PageRenderer renderer = (PageRenderer)
            page.HttpContext.RequestServices.GetService(typeof(PageRenderer))!;

        try
        {
            await renderer.WholePage(page, values);

            return false;
        }
        catch (Exception exception) when (exception.GetType().Name == "PageNotFound")
        {
            return true;
        }
    }

    private static Case Named(string name) => Cases.Single(item => item.Name == name);

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Page_ForAnIdThatNamesNothing_IsNotFound(string name)
    {
        Case item = Named(name);

        Assert.True(await IsMissing(item.Page(), Route(item, item.Unknown)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Page_ForAnIdThatExists_IsStillAPage(string name)
    {
        Case item = Named(name);

        Assert.False(await IsMissing(item.Page(), Route(item, item.Known)));
    }

    [Theory]
    [InlineData("genre", "99")]
    [InlineData("anime-theme", "3")]
    public async Task Grid_WhoseTitlesTheUserCannotSee_IsNotFound(string name, string hiddenOnly)
    {
        Assert.True(await IsMissing(Named(name).Page(), ("id", hiddenOnly)));
    }

    [Fact]
    public async Task InfoPage_ForATitleInAHiddenLibrary_IsNotFound()
    {
        Assert.True(
            await IsMissing(With(InfoPage()), ("kind", MediaTypes.MovieMediaType), ("id", "404"))
        );
    }

    [Fact]
    public async Task Special_WithNoItems_StaysAPage()
    {
        Case item = Named("special");

        Assert.False(
            await IsMissing(item.Page(), ("id", GridPageCatalog.EmptySpecialId.ToString()))
        );
    }

    [Fact]
    public async Task Watch_ForASpecialThatDoesNotExist_IsNotFound()
    {
        Assert.True(
            await IsMissing(WatchPage(), ("type", "specials"), ("id", Ulid.NewUlid().ToString()))
        );
    }

    [Fact]
    public async Task Watch_ForASpecialThatExists_IsStillAPage()
    {
        Assert.False(
            await IsMissing(
                WatchPage(),
                ("type", "specials"),
                ("id", GridPageCatalog.SpecialId.ToString())
            )
        );
    }

    [Fact]
    public async Task Watch_ForATypeNoPageKnows_IsNotFound()
    {
        Assert.True(await IsMissing(WatchPage(), ("type", "bogus"), ("id", "1")));
    }
}
