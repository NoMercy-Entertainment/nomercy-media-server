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
    public const string PageTitle = "library.base.my_lists";
    public const string EmptyTitle = "library.base.no_lists_yet";
    public const string EmptyMessage = "library.base.no_lists_yet_message";

    protected override string GridId => "lists";

    protected override Task<List<OverviewCardRow>> All() =>
        overview.Playlists(ClientInfo.Account.UserId(), Aborted);

    protected override IComponent? Card(OverviewCardRow row) => KitCards.Card(PageCard.From(row));

    protected override NMEmptyState EmptyList() => EmptyWith(EmptyTitle, EmptyMessage, "list");

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(PageTitle)]
    public NMPageTitle Title() => TitleOf(PageTitle);

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(ListNameFields.CreateLabel)]
    public Task<NMTextField?> NewList() => Task.FromResult<NMTextField?>(ListNameFields.Create());

    [Slot]
    [UpdateOn<VideoList>]
    public override Task<NMGrid?> Grid(string? after = null) => base.Grid(after);

    [Slot]
    [UpdateOn<VideoList>]
    [Words(EmptyTitle, EmptyMessage)]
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

    private Task<string?>? _name;

    // The title and the name field of one request read the name once.
    private Task<string?> NameOf(string id) =>
        _name ??= Guid.TryParse(id, out Guid listId) switch
        {
            true => items.Name(ClientInfo.Account.UserId(), listId, Aborted),
            false => Task.FromResult<string?>(null),
        };

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn<VideoList>]
    [Words(ListNameFields.DeleteTitle, ListNameFields.DeleteConfirm)]
    public async Task<NMPageTitle?> Title(string id) =>
        await NameOf(id) switch
        {
            null => null,
            { } name => new NMPageTitle()
                .WithTitle(NoMercy.Rune.Words.Verbatim(name))
                .WithActions(ListNameFields.Delete(Guid.Parse(id))),
        };

    [Slot]
    [UpdateOn<VideoList>]
    [Words(ListNameFields.RenameLabel)]
    public async Task<NMTextField?> ListName(string id) =>
        await NameOf(id) switch
        {
            null => null,
            { } name => ListNameFields.Rename(Guid.Parse(id), name),
        };

    [Slot]
    [UpdateOn<VideoList>]
    public override Task<NMGrid?> Grid(string id, string? after = null) => base.Grid(id, after);

    [Slot]
    [UpdateOn<VideoList>]
    [Words(NothingTitle, NothingMessage)]
    public override Task<NMEmptyState?> NothingToShow(string id) => base.NothingToShow(id);
}
