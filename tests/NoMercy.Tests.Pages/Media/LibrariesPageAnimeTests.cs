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

using Newtonsoft.Json.Linq;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The anime rows of the Rune Libraries page: the kit's group cards, as today's /libraries routes send them.</summary>
[Trait("Category", "Unit")]
public class LibrariesPageAnimeTests
{
    internal static LibrariesPageController PageWithNoAnime(Screen screen, string language)
    {
        LibrariesPageController page = LibrariesPageSlotTests.Overview(screen);
        page.ControllerContext = LibrariesPageSlotTests.ContextFor(screen, language);

        return page;
    }

    private const int ThemedFilm = 1001;

    // One made-up theme and one made-up season, each on the first film; no demographic. Read only, so shared.
    private static readonly BudgetDatabase WithAnime = new(extra: context =>
    {
        context.AnimeThemes.Add(
            new()
            {
                Id = 1,
                Name = "isekai",
                Description = "Another world.",
            }
        );
        context.AnimeThemeMovie.Add(new() { AnimeThemeId = 1, MovieId = ThemedFilm });
        context.AnimeSeasons.Add(
            new()
            {
                Id = 3,
                Year = 2024,
                Quarter = "WINTER",
            }
        );
        context.AnimeSeasonMovie.Add(new() { AnimeSeasonId = 3, MovieId = ThemedFilm });
    });

    private static LibrariesPageController PageWithAnime(Screen screen) =>
        LibrariesPageSlotTests.Overview(screen, WithAnime);

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tv)]
    public async Task Anime_IsOneRowOfGroupCardsPerKindThatHasAGroup(Screen screen)
    {
        List<NMCarousel> rows = [.. await PageWithAnime(screen).Anime()];

        Assert.Equal(
            ["library.base.anime_themes", "library.base.anime_seasons"],
            rows.Select(row => row.Title?.Key)
        );
        Assert.Equal(["/anime/themes", "/anime/seasons"], rows.Select(row => row.MoreLink));
        Assert.All(rows, row =>
            Assert.All(row.Items, item => Assert.Equal("NMGroupCard", item.Component))
        );
    }

    [Fact]
    public async Task Anime_SendsTheThemeAsTheKitGroupCardWithItsPostersAndItsCount()
    {
        NMCarousel themes = (await PageWithAnime(Screen.Phone).Anime()).First();
        NMGroupCard card = Assert.IsType<NMGroupCard>(Assert.Single(themes.Items).Props);

        Assert.Equal("Isekai", card.Title?.Key);
        Assert.False(card.Title?.Translate);
        Assert.Equal("/anime/themes/1", card.Link);
        Assert.Equal("anime-theme", card.Kind);
        Assert.Equal("Another world.", card.Overview);
        Assert.Equal(KitCards.GroupItems, card.Subtitle?.Key);
        Assert.Equal(1, (int?)JObject.FromObject(card.Subtitle!.Values!)["count"]);

        ItemPoster poster = Assert.Single(Assert.IsType<ItemPoster[]>(card.ItemPosters));
        Assert.False(string.IsNullOrEmpty(poster.Src));
        Assert.EndsWith($"/tmdb-images{poster.Src}?width={PagePoster.UrlWidth}", poster.Url);
        Assert.Equal(poster.Color ?? PageGroup.NeutralAccentColor, card.AccentColor);
    }

    [Fact]
    public async Task Anime_NamesASeasonByItsKeyWithTheYear()
    {
        NMCarousel seasons = (await PageWithAnime(Screen.Phone).Anime()).Last();
        NMGroupCard card = Assert.IsType<NMGroupCard>(Assert.Single(seasons.Items).Props);

        Assert.Equal("library.season.winter", card.Title?.Key);
        Assert.True(card.Title?.Translate);
        Assert.Equal(2024, (int?)JObject.FromObject(card.Title!.Values!)["year"]);
        Assert.Equal("/anime/seasons/3", card.Link);
    }

    [Fact]
    public async Task Anime_IsNoRowWhenTheServerHasNoAnime() =>
        Assert.Empty(await PageWithNoAnime(Screen.Phone, "en").Anime());

    [Fact]
    public void Index_PutsTheAnimeRowsBetweenTheLibrariesAndTheSections()
    {
        Assert.Equal(
            ["HomeCard", "Hero", "Libraries", "Anime", "Sections"],
            typeof(LibrariesPageController)
                .GetMethods()
                .Where(method =>
                    method.GetCustomAttributes(typeof(SlotAttribute), false).Length > 0
                )
                .Select(method => method.Name)
        );
    }
}
