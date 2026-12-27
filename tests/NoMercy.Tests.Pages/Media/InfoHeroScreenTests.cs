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

using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each screen gets the parts of the info hero that its own app shows today.</summary>
[Trait("Category", "MediaPages")]
public class InfoHeroScreenTests
{
    private static readonly BudgetDatabase Source = InfoBaselineCatalog.Catalog;

    private static async Task<NMInfoHero> Film(int id, Screen screen) =>
        (await InfoPages.On(Source, screen).InfoHero(MediaTypes.MovieMediaType, id.ToString()))!;

    private static UiAction PlayOf(NMInfoHero hero) =>
        hero.Actions!.Single(action => action.Id == "play");

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public async Task InfoHero_OnATouchScreen_HoldsTheFourListsOfTheAppAndNoLinksOrCredit(
        Screen screen
    )
    {
        NMInfoHero hero = await Film(InfoBaselineCatalog.FullFilmId, screen);

        Assert.Equal(
            ["info.genres", "info.writer", "info.director", "info.keywords"],
            hero.Info.Select(item => item.Props).OfType<NMTags>().Select(tags => tags.Header!.Key)
        );
        Assert.DoesNotContain(hero.Info, item => item.Props is NMCredit);
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public async Task InfoHero_OnATouchScreen_HoldsTheButtonsOfTheApp(Screen screen)
    {
        NMInfoHero hero = await Film(InfoBaselineCatalog.FullFilmId, screen);

        Assert.Equal(
            ["play", "trailer", "share", "like", "watch-list"],
            hero.Actions!.Select(action => action.Id)
        );
    }

    [Fact]
    public async Task InfoHero_OnTheDesktop_LinksGenresToTheirPageAndCompaniesToTheirSite()
    {
        NMInfoHero hero = await Film(InfoBaselineCatalog.FullFilmId, Screen.Desktop);

        Assert.Equal("/genres/18", LinkOf(hero, "genre"));
        Assert.Equal("https://pictures.example.com/", LinkOf(hero, "company"));
        Assert.Null(LinkOf(hero, "keyword"));
    }

    private static string? LinkOf(NMInfoHero hero, string kind) =>
        hero
            .Info.Select(item => item.Props)
            .OfType<NMTags>()
            .Single(tags => tags.Kind == kind)
            .Items!.Single()
            .Link;

    [Fact]
    public async Task InfoHero_OnTheDesktop_NamesTheHeartAfterWhatAPressDoes()
    {
        NMInfoHero hero = await Film(InfoBaselineCatalog.FullFilmId, Screen.Desktop);
        UiAction like = hero.Actions!.Single(action => action.Id == "like");

        Assert.Equal(
            like.IsOn switch
            {
                true => "components.buttons.remove_from_liked",
                _ => "components.buttons.add_to_liked",
            },
            like.Title!.Key
        );
    }

    [Fact]
    public async Task InfoHero_OnATv_HoldsTheThreeButtonsOfTheAppAlone()
    {
        NMInfoHero hero = await Film(InfoBaselineCatalog.FullFilmId, Screen.Tv);

        Assert.Equal(["play", "trailer", "watch-list"], hero.Actions!.Select(action => action.Id));
        Assert.Equal("playCircle", hero.Actions!.Single(action => action.Id == "trailer").Icon);
        Assert.Empty(hero.Info);
    }

    [Fact]
    public async Task BigPicture_OnATv_ShowsTheTitleWithItsOverviewAndPicture()
    {
        NMHero? picture = await InfoPages
            .On(Source, Screen.Tv)
            .BigPicture(MediaTypes.MovieMediaType, InfoBaselineCatalog.FullFilmId.ToString());
        NMInfoHero desktop = await Film(InfoBaselineCatalog.FullFilmId, Screen.Desktop);

        Assert.False(string.IsNullOrEmpty(picture!.Overview));
        Assert.Equal(
            desktop.Info.Select(item => item.Props).OfType<NMOverview>().Single().Text,
            picture.Overview
        );
        Assert.False(string.IsNullOrEmpty(picture.Title));
        Assert.False(string.IsNullOrEmpty(picture.Backdrop));
    }

    [Fact]
    public async Task InfoHero_WithoutAFileOnTheDesktop_OffersEachServiceOfTheCountryOnce()
    {
        UiAction play = PlayOf(await Film(InfoBaselineCatalog.OfflineFilmId, Screen.Desktop));

        Assert.Equal("library.base.watch_options", play.Title!.Key);
        Assert.NotEqual(true, play.IsDisabled);
        Assert.Equal("menu", play.Action.Kind);
        Assert.Equal(
            [
                ("Second Stream", "https://example.com/watch/602"),
                ("Made-up Stream", "https://example.com/watch/602"),
            ],
            play.Action.Items!.Select(item => (item.Title!.Key, item.Action.Target!))
        );
        Assert.All(play.Action.Items!, item => Assert.False(item.Title!.Translate));
        Assert.Equal(["/second.png", null], play.Action.Items!.Select(item => item.Image));
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tv)]
    public async Task InfoHero_WithoutAFileOnAnotherScreen_StaysTheMainButton(Screen screen)
    {
        UiAction play = PlayOf(await Film(InfoBaselineCatalog.OfflineFilmId, screen));

        Assert.Equal("info.unavailable", play.Title!.Key);
        Assert.True(play.IsPrimary);
        Assert.True(play.IsDisabled);
    }

    [Fact]
    public async Task InfoHero_WithAFile_PlaysAndNamesNoService()
    {
        NMInfoHero hero = await Film(InfoBaselineCatalog.FullFilmId, Screen.Desktop);

        Assert.Equal("navigate", PlayOf(hero).Action.Kind);
        Assert.DoesNotContain(hero.Info.Select(item => item.Props).OfType<NMTags>(), tags =>
            tags.Kind == "provider"
        );
    }
}
