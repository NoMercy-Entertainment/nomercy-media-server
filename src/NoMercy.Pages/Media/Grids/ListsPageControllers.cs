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
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Problems;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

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

    protected override HandList Hand => new("/lists", EmptyTitle);

    protected override NMEmptyState EmptyList() => EmptyWith(EmptyTitle, EmptyMessage, "list");

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(PageTitle, ListActions.CreateTitle)]
    public NMPageTitle Title() =>
        IsTv switch
        {
            true => TitleOf(PageTitle),
            false => TitleOf(PageTitle).WithActions(ListActions.Create()),
        };

    [Slot]
    [UpdateOn<VideoList>]
    [Words(
        KitCards.OneItem,
        KitCards.GroupItems,
        ListActions.CreateTitle,
        EmptyTitle,
        ListTvView.FirstListMessage
    )]
    public override async Task<NMGrid?> Grid(string? after = null)
    {
        NMGrid? lists = await base.Grid(after);

        return (IsTv && after is null, lists) switch
        {
            (true, null) => ListTvView.Started(
                new NMGrid().WithId(GridId),
                [EmptyWith(EmptyTitle, ListTvView.FirstListMessage, "list")]
            ),
            (true, { } held) => ListTvView.Started(held, (await Whole(Rows())).Select(Card)),
            _ => ClientInfo.Device.Screen switch
            {
                Screen.Phone => lists?.WithProperties(PhoneRoom),
                _ => lists,
            },
        };
    }

    // This page has no bar of letters at its edge, and its title keeps a gap over the cards (mobile/MyListsScreen.kt).
    private static readonly GridProperties PhoneRoom = new() { PaddingTop = 28, PaddingEnd = 16 };

    // On a TV the words stand in the grid, beside the tile.
    [Slot]
    [UpdateOn<VideoList>]
    [Words(EmptyTitle, EmptyMessage)]
    public override Task<NMEmptyState?> NothingToShow() =>
        IsTv switch
        {
            true => Task.FromResult<NMEmptyState?>(null),
            false => base.NothingToShow(),
        };
}

/// <summary>The titles of one list as a Rune page, beside today's GET /playlists/{id}.</summary>
[Tags("Media")]
[Page("pages/lists/{id}")]
[Authorize(Policy = MediaPermissionKeys.PlaylistsManage)]
public class ListPageController(PlaylistItemQueries items) : OffsetGridPage
{
    public const string EmptyTitle = "library.base.list_is_empty";
    public const string EmptyMessage = "library.base.list_is_empty_message";

    private const string GridId = "list-items";

    protected override HandList Hand => new("/lists", EmptyTitle);

    // A TV says it in one line under the icon.
    protected override NMEmptyState EmptyList() =>
        IsTv switch
        {
            true => new NMEmptyState().WithTitle(EmptyTitle).WithIcon("list"),
            false => EmptyWith(EmptyTitle, EmptyMessage, "list"),
        };

    // An id that is no Guid names no list.
    private async Task<List<ListPlace>> PlacesOf(string id) =>
        Guid.TryParse(id, out Guid listId) switch
        {
            true => ListPlace.Of(
                await items.Items(ClientInfo.Account.UserId(), listId, ClientInfo.Language, Aborted)
            ),
            false => [],
        };

    private RowPart<ListPlace> Places(string id) => InMemory(() => PlacesOf(id));

    private static NMCard Card(Guid listId, ListPlace place) =>
        KitCards
            .Card(PageCard.From(place.Item.Card) with { Link = ListItemActions.LinkOf(place.Item) })
            .WithMenu(ListItemActions.Of(listId, place));

    private Task<UserPlaylistDetail?>? _list;

    // The title and the description of one request read the list once.
    private Task<UserPlaylistDetail?> ListOf(string id) =>
        _list ??= Guid.TryParse(id, out Guid listId) switch
        {
            true => items.Detail(ClientInfo.Account.UserId(), listId, Aborted),
            false => Task.FromResult<UserPlaylistDetail?>(null),
        };

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Tv)]
    [NotFoundWhenEmpty]
    [UpdateOn<VideoList>]
    [Words(ListActions.EditTitle, ListActions.DeleteTitle, ListActions.DeleteConfirm)]
    public async Task<NMHero?> BigPicture(string id) =>
        await ListOf(id) switch
        {
            null => null,
            { } list => ListTvView.BigPicture(list, (await PlacesOf(id)).FirstOrDefault()),
        };

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop, Screen.Cast)]
    [NotFoundWhenEmpty]
    [UpdateOn<VideoList>]
    [Words(
        PageActions.BackTitle,
        ListActions.EditTitle,
        ListActions.DeleteTitle,
        ListActions.DeleteConfirm
    )]
    public async Task<NMPageTitle?> Title(string id) =>
        await ListOf(id) switch
        {
            null => null,
            { } list => new NMPageTitle()
                .WithTitle(NoMercy.Rune.Words.Verbatim(list.Name))
                .WithActions([.. WayBack(), ListActions.Edit(list), ListActions.Delete(list.Id)]),
        };

    // Today's app has a round arrow before the name, the web a button over it. A cast screen has no pointer.
    private IEnumerable<UiAction> WayBack() =>
        ClientInfo.Device.Screen switch
        {
            Screen.Cast => [],
            _ => [PageActions.Back().WithIcon("arrowLeft")],
        };

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop, Screen.Cast)]
    [UpdateOn<VideoList>]
    public async Task<NMOverview?> Description(string id) =>
        await ListOf(id) switch
        {
            { Description: { Length: > 0 } description } => NMOverview.From(description),
            _ => null,
        };

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    [UpdateOn<VideoList>]
    [Words(
        ListItemActions.PlayTitle,
        ListItemActions.NotPlayableTitle,
        ListItemActions.UpTitle,
        ListItemActions.DownTitle,
        ListItemActions.RemoveTitle
    )]
    public async Task<NMContainer?> Rows(string id) =>
        await PlacesOf(id) switch
        {
            [] => null,
            { } places => ListRows.Of(Guid.Parse(id), places, ClientInfo.Device.Screen),
        };

    /// <summary>A screen without a pointer shows cards; what a row has as buttons is in their menu.</summary>
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    [UpdateOn<VideoList>]
    [Words(ListItemActions.UpTitle, ListItemActions.DownTitle, ListItemActions.RemoveTitle)]
    public async Task<NMGrid?> Grid(string id, string? after = null)
    {
        NMGrid? titles = await GridOf(GridId, after, Places(id), place =>
            Card(Guid.Parse(id), place)
        );

        return IsTv switch
        {
            true => ListTvView.Titles(titles),
            false => titles,
        };
    }

    [Slot]
    [UpdateOn<Library>]
    [UpdateOn<VideoList>]
    [Words(EmptyTitle, EmptyMessage)]
    public Task<NMEmptyState?> NothingToShow(string id) => NothingOf(Places(id));

    /// <summary>Two titles trade places; only the owner's own screens hear of it.</summary>
    [HttpPost("items/swap")]
    public async Task<WriteAnswer> Swap(
        Guid id,
        [FromBody] ListSwap swap,
        [FromServices] UserPlaylistEdits edits,
        [FromServices] IEventBus events
    )
    {
        Guid userId = ClientInfo.Account.UserId();
        if (!await edits.SwapItemsAsync(id, userId, swap.Item, swap.With, Aborted))
            throw new ServerError(ProblemCatalogue.Content.NotFound, "List item not found");

        await events.PublishAsync(
            new VideoListChangedEvent { UserId = userId, ListId = id },
            Aborted
        );

        return new() { Change = Change.Of<VideoList>() };
    }
}
