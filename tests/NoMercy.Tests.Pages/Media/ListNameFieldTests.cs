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

/// <summary>The create and rename fields of the list pages send the typed name to today's list routes.</summary>
[Trait("Category", "MediaPages")]
public class ListNameFieldTests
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
    public async Task NewList_SubmitPostsToTheCreateRouteOfTodaysEndpoint()
    {
        NMTextField field = Assert.IsType<NMTextField>(await ListsPage().NewList());

        Assert.Equal(ListNameFields.CreateId, field.Action);
        Assert.Equal(string.Empty, field.Value);
        Assert.Equal(("request", "POST", "/playlists"), Submit(field));
    }

    [Fact]
    public async Task ListName_HoldsTheStoredNameAndSubmitPatchesTheRenameRoute()
    {
        NMTextField field = Assert.IsType<NMTextField>(
            await ListPage().ListName(MediaPageCatalog.ListId.ToString())
        );

        Assert.Equal("Weekend", field.Value);
        Assert.Equal(ListNameFields.RenameId, field.Action);
        Assert.Equal(("request", "PATCH", $"/playlists/{MediaPageCatalog.ListId}"), Submit(field));
    }

    [Fact]
    public async Task ListName_OfAListTheUserDoesNotOwn_IsNothing()
    {
        Assert.Null(await ListPage().Title(MediaPageCatalog.ForeignListId.ToString()));
        Assert.Null(await ListPage().Title("not-a-guid"));
        Assert.Null(await ListPage().ListName(MediaPageCatalog.ForeignListId.ToString()));
        Assert.Null(await ListPage().ListName("not-a-guid"));
    }

    private static (string?, string?, string?) Submit(NMTextField field) =>
        (
            field.On![Triggers.Submit].Kind,
            field.On[Triggers.Submit].Method,
            field.On[Triggers.Submit].Target
        );
}
