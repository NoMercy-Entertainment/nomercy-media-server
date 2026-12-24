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

using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using NoMercy.Tests.Pages.Golden;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Every card and row says what it shows and where it loads again alone.</summary>
[Trait("Category", "MediaPages")]
[Collection(SeededTests.Name)]
public sealed class OneCardTests
{
    private const string TestFilm = "movie/11";

    private static readonly HashSet<string> CardsAndRows =
    [
        nameof(NMCard),
        nameof(NMEpisodeCard),
        nameof(NMGenreCard),
        nameof(NMGroupCard),
        nameof(NMHomeCard),
        nameof(NMMusicCard),
        nameof(NMMusicHomeCard),
        nameof(NMTitleRow),
        nameof(NMTrackRow),
    ];

    private static readonly GoldenCase[] Cases =
    [
        .. MediaDataTests.Cases,
        .. InfoDataTests.Cases,
        .. MusicDataTests.Cases,
    ];

    public static TheoryData<string> Files() => [.. Cases.Select(golden => golden.File)];

    private static TPage AskedAlone<TPage>(TPage page, string thing)
        where TPage : PageController
    {
        page.HttpContext.Request.QueryString = QueryString.Create("only", thing);
        return page;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task EveryCardAndRowOfAPage_HasItsOwnAddress(string file)
    {
        GoldenCase golden = Cases.Single(each => each.File == file);

        JObject answer = JObject.Parse(await GoldenPages.Render(golden));

        Assert.Empty(
            answer
                .Descendants()
                .OfType<JObject>()
                .Where(node => CardsAndRows.Contains(node.Value<string>("component") ?? ""))
                .Where(node => node["props"]?["shows"] is null || node["props"]?["target"] is null)
                .Select(node => node.Value<string>("id"))
        );
    }

    [Fact]
    public async Task Genres_AskedForOneTitle_PickThatTitle()
    {
        IEnumerable<NMCarousel> rows = await AskedAlone(
                HomePageSlotTests.PageFor(Screen.Desktop, over: PageDatabases.GenreOrder),
                "movie/44"
            )
            .Genres();

        Assert.Equal(
            ["/movie/44"],
            Assert.Single(rows).Items.Select(item => Assert.IsType<NMCard>(item.Props).Link)
        );
    }

    [Theory]
    [InlineData(TestFilm, "/movie/11")]
    [InlineData("movie/999", null)]
    public async Task HomeCard_AskedForOneTitle_IsThatTitleOrNothing(string thing, string? link)
    {
        NMHomeCard? card = await AskedAlone(HomePageSlotTests.PageFor(Screen.Desktop), thing)
            .HomeCard();

        Assert.Equal(link, card?.Link);
    }

    [Theory]
    [InlineData(TestFilm, "/movie/11")]
    [InlineData("movie/999", null)]
    public async Task LibrariesHomeCard_AskedForOneTitle_IsThatTitleOrNothing(
        string thing,
        string? link
    )
    {
        NMHomeCard? card = await AskedAlone(LibrariesPageSlotTests.Overview(Screen.Phone), thing)
            .HomeCard();

        Assert.Equal(link, card?.Link);
    }

    [Fact]
    public void AThing_IsNamedInSmallLetters() =>
        Assert.Equal("track/ab-cd", Shown.As("track", "AB-CD"));

    [Theory]
    [InlineData(TestFilm, 1)]
    [InlineData("tv/11", 0)]
    [InlineData("movie/eleven", 0)]
    [InlineData(null, 0)]
    public void NumbersOf_ReadsOnlyAThingOfThatKind(string? thing, int found) =>
        Assert.Equal(found, Shown.NumbersOf(thing, MediaTypes.MovieMediaType).Length);
}
