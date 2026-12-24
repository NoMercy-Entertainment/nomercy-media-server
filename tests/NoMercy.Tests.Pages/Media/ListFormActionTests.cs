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

using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The list pages offer "Create list" and "Edit"; the client opens its own form for them.</summary>
[Trait("Category", "MediaPages")]
public class ListFormActionTests
{
    private static readonly BudgetDatabase Source = MediaPageCatalog.Catalog;

    private static ListsPageController ListsPage() =>
        new(new OverviewQueries(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    private static ListPageController ListPage() =>
        new(new PlaylistItemQueries(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Desktop),
        };

    [Fact]
    public void Lists_TitleOffersAnAccentButtonThatOpensAnEmptyForm()
    {
        UiAction create = Assert.Single(ListsPage().Title().Actions ?? []);

        Assert.Equal(ListActions.CreateId, create.Id);
        Assert.Equal(ListActions.CreateTitle, create.Title?.Key);
        Assert.True(create.IsPrimary);
        Assert.Equal(
            (ListActions.OpenForm, string.Empty),
            (create.Action.Kind, create.Action.Target)
        );
        Assert.Null(create.Action.Body);
    }

    [Fact]
    public async Task List_EditOpensTheFormWithTheNameAndTheDescriptionOfTheList()
    {
        string id = MediaPageCatalog.ListId.ToString();
        NMPageTitle title = Assert.IsType<NMPageTitle>(await ListPage().Title(id));
        UiAction edit = Assert.Single(title.Actions ?? [], action =>
            action.Id == ListActions.EditId
        );
        Dictionary<string, string> body = Assert.IsType<Dictionary<string, string>>(
            edit.Action.Body
        );

        Assert.Equal((ListActions.OpenForm, id), (edit.Action.Kind, edit.Action.Target));
        Assert.Equal("Weekend", body["name"]);
        Assert.Equal("Films for a rainy day", body["description"]);
    }

    [Fact]
    public async Task List_ShowsItsDescriptionUnderTheTitle()
    {
        NMOverview description = Assert.IsType<NMOverview>(
            await ListPage().Description(MediaPageCatalog.ListId.ToString())
        );

        Assert.Equal("Films for a rainy day", description.Text);
    }

    [Fact]
    public async Task List_OfAnotherUserOrWithoutAnId_IsNothing()
    {
        Assert.Null(await ListPage().Title(MediaPageCatalog.ForeignListId.ToString()));
        Assert.Null(await ListPage().Title("not-a-guid"));
        Assert.Null(await ListPage().Description(MediaPageCatalog.ForeignListId.ToString()));
        Assert.Null(await ListPage().Description("not-a-guid"));
    }
}
