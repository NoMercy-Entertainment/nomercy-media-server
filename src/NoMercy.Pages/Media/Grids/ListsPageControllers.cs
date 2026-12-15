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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The lists of the user as a Rune page, beside today's GET /playlists.</summary>
[Tags("Media")]
[Page("pages/lists")]
[Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
public class ListsPageController(OverviewQueries overview) : ListGridPage<OverviewCardRow>
{
    protected override string GridId => "lists";

    protected override Task<List<OverviewCardRow>> All() =>
        overview.Playlists(ClientInfo.Account.UserId(), Aborted);

    protected override IComponent? Card(OverviewCardRow row) => KitCards.Card(PageCard.From(row));

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(ListNameFields.CreateLabel)]
    public Task<NMTextField?> NewList() => Task.FromResult<NMTextField?>(ListNameFields.Create());

    [Slot]
    [UpdateOn<VideoList>]
    public override Task<NMGrid?> Grid(string? after = null) => base.Grid(after);

    [Slot]
    [UpdateOn<VideoList>]
    [Words(NothingTitle, NothingMessage)]
    public override Task<NMEmptyState?> NothingToShow() => base.NothingToShow();
}

/// <summary>The movies and shows of one list as a Rune page, beside today's GET /playlists/{id}.</summary>
[Tags("Media")]
[Page("pages/lists/{id}")]
[Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
public class ListPageController(PlaylistItemQueries items) : DetailGridPage
{
    protected override string GridId => "list-items";

    // An id that is no Guid names no list.
    protected override Task<List<TitleCardRow>> All(string id) =>
        Guid.TryParse(id, out Guid listId) switch
        {
            true => items.Titles(ClientInfo.Account.UserId(), listId, ClientInfo.Language, Aborted),
            false => Task.FromResult<List<TitleCardRow>>([]),
        };

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn<VideoList>]
    [Words(ListNameFields.RenameLabel, ListNameFields.DeleteTitle, ListNameFields.DeleteConfirm)]
    public async Task<NMTextField?> ListName(string id)
    {
        string? name = Guid.TryParse(id, out Guid listId) switch
        {
            true => await items.Name(ClientInfo.Account.UserId(), listId, Aborted),
            false => null,
        };

        return name switch
        {
            null => null,
            _ => ListNameFields.Rename(listId, name).WithActions(ListNameFields.Delete(listId)),
        };
    }

    [Slot]
    [UpdateOn<VideoList>]
    public override Task<NMGrid?> Grid(string id, string? after = null) => base.Grid(id, after);

    [Slot]
    [UpdateOn<VideoList>]
    [Words(NothingTitle, NothingMessage)]
    public override Task<NMEmptyState?> NothingToShow(string id) => base.NothingToShow(id);
}
