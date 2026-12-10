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

using I18N.DotNet;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>The anime rows of the Rune Libraries page: the kit's group cards, as today's /libraries routes send them.</summary>
[Trait("Category", "Unit")]
public class LibrariesPageAnimeTests
{
    /// <summary>A service whose repositories hold no anime: the page shows no anime row.</summary>
    internal static AnimeGroupRowsService NoAnime() =>
        new(
            Mock.Of<IAnimeThemeRepository>(),
            Mock.Of<IAnimeDemographicRepository>(),
            Mock.Of<IAnimeSeasonRepository>(),
            Mock.Of<IServerConfigurationRepository>(),
            TimeProvider.System
        );

    private static AnimeGroupRowsService WithAnime()
    {
        Mock<IAnimeThemeRepository> themes = new() { DefaultValue = DefaultValue.Empty };
        Mock<IAnimeDemographicRepository> demographics = new()
        {
            DefaultValue = DefaultValue.Empty,
        };
        Mock<IAnimeSeasonRepository> seasons = new() { DefaultValue = DefaultValue.Empty };

        themes.Setup(r => r.AnyThemedTitlesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        themes
            .Setup(r =>
                r.GetTopThemeIdsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<AnimeCarouselOrder>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([1]);
        themes
            .Setup(r =>
                r.GetThemesWithCountsByIdsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                new AnimeThemeWithCountsDto
                {
                    Id = 1,
                    Name = "Isekai",
                    TvShowsWithVideo = 3,
                    Description = "Another world.",
                    ItemPosters =
                    [
                        new GroupPoster("/a.jpg", null, "#ff2200"),
                        new GroupPoster("/b.jpg", null),
                    ],
                },
            ]);
        demographics
            .Setup(r =>
                r.GetTopDemographicIdsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<AnimeCarouselOrder>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);
        demographics
            .Setup(r =>
                r.GetDemographicsWithCountsByIdsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);
        seasons
            .Setup(r =>
                r.GetTopSeasonIdsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<AnimeCarouselOrder>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([3]);
        seasons
            .Setup(r =>
                r.GetSeasonsWithCountsByIdsAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyList<int>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                new AnimeSeasonWithCountsDto
                {
                    Id = 3,
                    Year = 2024,
                    Quarter = "WINTER",
                    TvShowsWithVideo = 1,
                },
            ]);

        return new(
            themes.Object,
            demographics.Object,
            seasons.Object,
            Mock.Of<IServerConfigurationRepository>(),
            TimeProvider.System
        );
    }

    private static LibrariesPageController Page(Screen screen, AnimeGroupRowsService anime)
    {
        LibrariesGoldenTests.Fakes fakes = LibrariesGoldenTests.FakeData();

        return new(LibrariesGoldenTests.ServiceWith(fakes, LibrariesGoldenTests.Client(screen)), anime)
        {
            ControllerContext = LibrariesPageSlotTests.ContextFor(screen),
        };
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tv)]
    public async Task Anime_IsOneRowOfGroupCardsPerKindThatHasAGroup(Screen screen)
    {
        List<NMCarousel> rows = [.. await Page(screen, WithAnime()).Anime()];

        Assert.Equal(["Anime Themes", "Anime Seasons"], rows.Select(row => row.Title?.Key));
        Assert.Equal(["/anime/themes", "/anime/seasons"], rows.Select(row => row.MoreLink));
        Assert.All(
            rows,
            row => Assert.All(row.Items, item => Assert.Equal("NMGroupCard", item.Component))
        );
    }

    [Fact]
    public async Task Anime_SendsTheThemeAsTheKitGroupCardWithItsPostersAndItsCount()
    {
        NMCarousel themes = (await Page(Screen.Phone, WithAnime()).Anime()).First();
        NMGroupCard card = Assert.IsType<NMGroupCard>(Assert.Single(themes.Items).Props);

        Assert.Equal("Isekai", card.Title?.Key);
        Assert.False(card.Title?.Translate);
        Assert.Equal("/anime/themes/1", card.Link);
        Assert.Equal("anime-theme", card.Kind);
        Assert.Equal("#ff2200", card.AccentColor);
        Assert.Equal("Another world.", card.Overview);
        Assert.Equal(KitCards.GroupItems, card.Subtitle?.Key);
        Assert.Equal(3, (int?)JObject.FromObject(card.Subtitle!.Values!)["count"]);

        GroupPoster[] posters = Assert.IsType<GroupPoster[]>(card.ItemPosters);

        Assert.Equal(["/a.jpg", "/b.jpg"], posters.Select(poster => poster.Src));
        Assert.Equal("#ff2200", posters[0].Color);
    }

    [Fact]
    public async Task Anime_NamesASeasonByItsKeyWithTheYear()
    {
        NMCarousel seasons = (await Page(Screen.Phone, WithAnime()).Anime()).Last();
        NMGroupCard card = Assert.IsType<NMGroupCard>(Assert.Single(seasons.Items).Props);

        Assert.Equal("Winter {year}", card.Title?.Key);
        Assert.True(card.Title?.Translate);
        Assert.Equal(2024, (int?)JObject.FromObject(card.Title!.Values!)["year"]);
    }

    [Fact]
    public async Task Anime_IsNoRowWhenTheServerHasNoAnime() =>
        Assert.Empty(await Page(Screen.Phone, NoAnime()).Anime());

    [Fact]
    public async Task Index_PutsTheAnimeRowsBetweenTheLibrariesAndTheSections()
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

    [Fact]
    public void Dutch_HasTheWordsOfTheAnimeRows()
    {
        Localizer localizer = new();
        localizer.LoadXML(typeof(LibrariesPageController).Assembly, "Resources.I18N.xml", "nl");
        LocalizationHelper.UseForCurrentRequest(localizer);

        LibrariesPageController page = Page(Screen.Phone, NoAnime());
        page.ControllerContext = LibrariesPageSlotTests.ContextFor(Screen.Phone, "nl");
        Translations words = page.Translations();

        // "Winter {year}" is the same in Dutch, and a word equal to its key is not sent.
        foreach (string key in LibrariesPageController.Words[6..].Except(["Winter {year}"]))
            Assert.True(words.Texts.ContainsKey(key), $"no Dutch text for \"{key}\"");
    }
}
