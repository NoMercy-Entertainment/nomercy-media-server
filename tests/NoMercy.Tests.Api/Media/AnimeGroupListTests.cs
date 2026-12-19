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
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Database.Queries.Anime;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Media;

[Trait("Category", "Unit")]
public class AnimeGroupListTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly ControllerContext SignedIn = new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new(
                new ClaimsIdentity([new(ClaimTypes.NameIdentifier, UserId.ToString())], "test")
            ),
        },
    };

    private static AnimeGroupSeed Seed() => new(UserId);

    // A theme whose titles carry these posters, in this order.
    private static AnimeGroupSeed Theme(
        AnimeGroupSeed seed,
        int id,
        string name,
        params string[] posters
    ) => seed.Theme(id, name, seed.ShowsWithPosters(posters));

    private static AnimeGroupSeed Season(AnimeGroupSeed seed, int id, int year, string quarter) =>
        seed.Season(id, year, quarter, seed.ShowsWithPosters($"/season-{id}.jpg"));

    private static async Task<List<ComponentEnvelope>> Themes(
        AnimeGroupSeed seed,
        string? version = null
    )
    {
        using InMemoryMedia media = seed.Build();
        AnimeThemesController controller = new(new AnimeThemeQueries(media))
        {
            ControllerContext = SignedIn,
        };

        IActionResult result = await controller.Themes(new() { Version = version });

        return
        [
            .. Assert.IsType<ComponentResponse>(Assert.IsType<OkObjectResult>(result).Value).Data,
        ];
    }

    private static AnimeGroupSeed Demographic(AnimeGroupSeed seed, int id, string name) =>
        seed.Demographic(id, name, seed.ShowsWithPosters($"/demographic-{id}.jpg"));

    private static async Task<List<ComponentEnvelope>> Demographics(
        AnimeGroupSeed seed,
        string? version = null
    )
    {
        using InMemoryMedia media = seed.Build();
        AnimeDemographicsController controller = new(new AnimeDemographicQueries(media))
        {
            ControllerContext = SignedIn,
        };

        IActionResult result = await controller.Demographics(new() { Version = version });

        return
        [
            .. Assert.IsType<ComponentResponse>(Assert.IsType<OkObjectResult>(result).Value).Data,
        ];
    }

    private static async Task<List<ComponentEnvelope>> Seasons(
        AnimeGroupSeed seed,
        string? version = null
    )
    {
        using InMemoryMedia media = seed.Build();
        AnimeSeasonsController controller = new(new AnimeSeasonQueries(media))
        {
            ControllerContext = SignedIn,
        };

        IActionResult result = await controller.Seasons(new() { Version = version });

        return
        [
            .. Assert.IsType<ComponentResponse>(Assert.IsType<OkObjectResult>(result).Value).Data,
        ];
    }

    private static ContainerProps Props(ComponentEnvelope envelope) =>
        (ContainerProps)envelope.Props;

    // version=lolomo answers one NMLolomo; its items are the rows.
    private static List<ComponentEnvelope> LolomoRows(List<ComponentEnvelope> page)
    {
        ComponentEnvelope lolomo = Assert.Single(page);
        Assert.Equal("NMLolomo", lolomo.Component);
        return [.. Assert.IsType<LolomoProps>(lolomo.Props).Items];
    }

    private static GroupCardData Data(ComponentEnvelope card) =>
        ((LeafProps<GroupCardData>)card.Props).Data!;

    [Fact]
    public async Task Themes_AreOneGridOfGroupCards_WithTheirPosters()
    {
        List<ComponentEnvelope> page = await Themes(Theme(Seed(), 7, "action", "/a.jpg", "/b.jpg"));

        ComponentEnvelope grid = Assert.Single(page);
        Assert.Equal("NMGrid", grid.Component);
        Assert.Equal("anime-themes", (string)Props(grid).Id);
        ComponentEnvelope card = Assert.Single(Props(grid).Items);
        Assert.Equal("NMGroupCard", card.Component);
        Assert.Equal(7, Data(card).Id);
        Assert.Equal("Action", Data(card).Title);
        Assert.Equal("anime-theme", Data(card).Type);
        Assert.Equal("/anime/themes/7", Data(card).Link.ToString());
        Assert.Equal(["/a.jpg", "/b.jpg"], Data(card).ItemPosters.Select(poster => poster.Src));
    }

    // Only groups the user can play show (baa4feaca).
    [Fact]
    public async Task Themes_WithoutAnythingToPlay_AreLeftOut()
    {
        List<ComponentEnvelope> page = await Themes(
            Theme(Seed(), 1, "action", "/action.jpg").Theme(2, "empty", [])
        );

        Assert.Equal([1], Props(Assert.Single(page)).Items.Select(card => Data(card).Id));
    }

    // The lolomo switch gives letter rows like the library and genre routes.
    [Fact]
    public async Task Themes_Lolomo_AreLetterRows_WithNeighbors()
    {
        AnimeGroupSeed seed = Seed();
        Theme(seed, 1, "comedy", "/1.jpg");
        Theme(seed, 2, "action", "/2.jpg");
        Theme(seed, 3, "adventure", "/3.jpg");
        Theme(seed, 4, "2.5 dimensional", "/4.jpg");
        List<ComponentEnvelope> rows = LolomoRows(await Themes(seed, "lolomo"));

        Assert.All(rows, row => Assert.Equal("NMCarousel", row.Component));
        Assert.Equal(["#", "A", "C"], rows.Select(row => Props(row).Title));
        Assert.Equal(["#", "A", "C"], rows.Select(row => (string)Props(row).Id));
        Assert.Null(Props(rows[0]).PreviousId);
        Assert.Equal("A", (string?)Props(rows[0]).NextId);
        Assert.Equal(
            ["Action", "Adventure"],
            Props(rows[1]).Items.Select(card => Data(card).Title)
        );
        Assert.All(rows.SelectMany(row => Props(row).Items), card =>
            Assert.Equal("NMGroupCard", card.Component)
        );
    }

    [Fact]
    public async Task Demographics_AreOneGridOfGroupCards()
    {
        List<ComponentEnvelope> page = await Demographics(
            Demographic(Seed(), 3, "shounen").Demographic(4, "empty", [])
        );

        ComponentEnvelope grid = Assert.Single(page);
        Assert.Equal("NMGrid", grid.Component);
        Assert.Equal("anime-demographics", (string)Props(grid).Id);
        ComponentEnvelope card = Assert.Single(Props(grid).Items);
        Assert.Equal("NMGroupCard", card.Component);
        Assert.Equal(3, Data(card).Id);
        Assert.Equal("Shounen", Data(card).Title);
        Assert.Equal("anime-demographic", Data(card).Type);
        Assert.Equal("/anime/demographics/3", Data(card).Link.ToString());
    }

    [Fact]
    public async Task Demographics_Lolomo_AreLetterRows_WithNeighbors()
    {
        AnimeGroupSeed seed = Seed();
        Demographic(seed, 1, "shounen");
        Demographic(seed, 2, "josei");
        Demographic(seed, 3, "seinen");
        List<ComponentEnvelope> rows = LolomoRows(await Demographics(seed, "lolomo"));

        Assert.All(rows, row => Assert.Equal("NMCarousel", row.Component));
        Assert.Equal(["J", "S"], rows.Select(row => Props(row).Title));
        // NMLolomo links each row to the rows it really holds, not to the
        // adjacent letters: J and S are neighbors, with nothing beyond them.
        Assert.Null(Props(rows[0]).PreviousId);
        Assert.Equal("S", (string?)Props(rows[0]).NextId);
        Assert.Equal("J", (string?)Props(rows[1]).PreviousId);
        Assert.Null(Props(rows[1]).NextId);
        Assert.Equal(["Seinen", "Shounen"], Props(rows[1]).Items.Select(card => Data(card).Title));
        Assert.All(rows.SelectMany(row => Props(row).Items), card =>
            Assert.Equal("NMGroupCard", card.Component)
        );
    }

    [Fact]
    public async Task Seasons_AreOneGridOfGroupCards()
    {
        List<ComponentEnvelope> page = await Seasons(
            Season(Seed(), 5, 2024, "FALL").Season(6, 2020, "WINTER", [])
        );

        ComponentEnvelope grid = Assert.Single(page);
        Assert.Equal("NMGrid", grid.Component);
        Assert.Equal("anime-seasons", (string)Props(grid).Id);
        ComponentEnvelope card = Assert.Single(Props(grid).Items);
        Assert.Equal("NMGroupCard", card.Component);
        Assert.Equal(5, Data(card).Id);
        Assert.Equal(2024, Data(card).Year);
        Assert.Equal("FALL", Data(card).Quarter);
        Assert.Equal("anime-season", Data(card).Type);
        Assert.Equal("/anime/seasons/5", Data(card).Link.ToString());
    }

    // The web card reads every key of a poster's palette: pickPaletteColor
    // walks all six for the band color, and the front poster's gradient takes
    // three (app-web NMGroupCard.vue:75, colorHelper.ts:203-210,
    // useImageStyles.ts:68-71). Anything beyond those six is dead weight on
    // a themes page of ~1600 posters. `url` is the full image address a
    // generic card shows as-is; `src` stays for older clients.
    [Fact]
    public async Task GroupPoster_SendsOnlyThePaletteKeysTheCardReads()
    {
        const string palette = """
            {"poster":{"dominant":"#111111","primary":"#222222","lightVibrant":"#333333",
            "darkVibrant":"#444444","lightMuted":"#555555","darkMuted":"#666666"}}
            """;
        AnimeGroupSeed seed = Seed().Show(1, "Show", "/a.jpg", palette);
        List<ComponentEnvelope> page = await Themes(seed.Theme(1, "action", [1]));

        JObject poster = (JObject)
            JObject
                .Parse(JsonConvert.SerializeObject(ComponentResponse.From(page[0])))
                .SelectToken("$.data[0].props.items[0].props.data.item_posters[0]")!;

        Assert.Equal(
            ["src", "color_palette", "color", "url"],
            poster.Properties().Select(p => p.Name)
        );
        Assert.Equal(
            ["dominant", "primary", "lightVibrant", "darkVibrant", "lightMuted", "darkMuted"],
            ((JObject)poster["color_palette"]!).Properties().Select(p => p.Name)
        );
    }

    // A poster behind the front ones has no palette to send; the key is left
    // out rather than sent as null, so the page of ~1600 posters stays small.
    [Fact]
    public async Task GroupPoster_WithoutPalette_SendsSrcAndColorOnly()
    {
        const string palette = """{"poster":{"darkVibrant":"#404040"}}""";
        AnimeGroupSeed seed = Seed()
            .Show(1, "A", "/a.jpg")
            .Show(2, "B", "/b.jpg")
            .Show(3, "C", "/c.jpg", palette);
        List<ComponentEnvelope> page = await Themes(seed.Theme(1, "action", [1, 2, 3]));

        JObject poster = (JObject)
            JObject
                .Parse(JsonConvert.SerializeObject(ComponentResponse.From(page[0])))
                .SelectToken("$.data[0].props.items[0].props.data.item_posters[2]")!;

        Assert.Equal(["src", "color", "url"], poster.Properties().Select(p => p.Name));
        Assert.Equal("#404040", poster["color"]);
    }

    [Fact]
    public async Task Seasons_Lolomo_AreYearRows_NewestFirst_QuartersInOrder()
    {
        AnimeGroupSeed seed = Seed();
        Season(seed, 1, 2023, "SPRING");
        Season(seed, 2, 2024, "FALL");
        Season(seed, 3, 2024, "WINTER");
        Season(seed, 4, 2024, "SUMMER");
        List<ComponentEnvelope> rows = LolomoRows(await Seasons(seed, "lolomo"));

        Assert.Equal(["2024", "2023"], rows.Select(row => Props(row).Title));
        Assert.Null(Props(rows[0]).PreviousId);
        Assert.Equal("2023", (string?)Props(rows[0]).NextId);
        Assert.Equal(
            ["WINTER", "SUMMER", "FALL"],
            Props(rows[0]).Items.Select(card => Data(card).Quarter)
        );
    }

    // The cached answer must never cross shapes (grid vs lolomo).
    [Theory]
    [InlineData(typeof(AnimeThemesController), "Themes")]
    [InlineData(typeof(AnimeDemographicsController), "Demographics")]
    [InlineData(typeof(AnimeSeasonsController), "Seasons")]
    public void ListEndpoint_CacheVariesByVersion(Type controller, string action)
    {
        ResponseCacheAttribute cache = controller
            .GetMethod(action)!
            .GetCustomAttribute<ResponseCacheAttribute>()!;

        // Never stored is the strongest form: nothing cached can cross shapes.
        Assert.True(cache.NoStore || cache.VaryByQueryKeys?.Contains("version") == true);
        Assert.True(string.IsNullOrEmpty(cache.VaryByHeader));
    }
}
