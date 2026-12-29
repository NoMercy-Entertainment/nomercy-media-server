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

using NoMercy.Authorization;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The page of a collection or a special: its hero, its titles, then its people and pictures.</summary>
public abstract class TitleSetPage(TitleSetQueries sets) : DetailGridPage
{
    public const string TitlesRowTitle = "library.base.collections";

    private Task<TitleSetHead?>? _head;

    // Today's app shows the titles of a set in one row under the hero, not in a grid.
    protected override bool DrawsGrid =>
        ClientInfo.Device.Screen is not (Screen.Phone or Screen.Tablet or Screen.Tv);

    /// <summary>The permission that opens the manager's menu.</summary>
    protected abstract string ManagePermission { get; }

    protected abstract UiAction[] ManagerItems(string id, Uri link);

    // One read for the page: the TV draws two slots from it.
    private Task<TitleSetHead?> HeadLoad(string id) => _head ??= sets.Head(id, Aborted);

    [Slot(Order = AbovePageSlots)]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> BigPicture(string id) => (await HeadLoad(id))?.ToBigPicture();

    [Slot(Order = AbovePageSlots)]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<WatchList>]
    public async Task<NMInfoHero?> InfoHero(string id)
    {
        if (await HeadLoad(id) is not { } head)
            return null;

        UiAction[] managerItems = ClientInfo.Account.Can(ManagePermission) switch
        {
            true => ManagerItems(id, new(PageCard.From(head.Card).Link, UriKind.Relative)),
            false => [],
        };

        NameAfter(head.Card.Title);

        return head.ToInfoHero(ClientInfo.Device.Screen, managerItems);
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    [Words(TitlesRowTitle)]
    public async Task<NMCarousel?> Titles(string id)
    {
        NMCarousel? row = CardRows.From(TitlesRowTitle, (await All(id)).Select(PageCard.From));

        // A TV draws every row of the page with cards of one size.
        return IsHandScreen switch
        {
            true => row?.WithCardSize(CarouselCardSize.Large),
            false => row,
        };
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Cast(string id) =>
        CardRows.People(
            RowKind.Cast,
            (await sets.Cast(id, Aborted)).CastOfSet(ClientInfo.Device.Screen)
        );

    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Crew(string id) =>
        CardRows.People(
            RowKind.Crew,
            (await sets.Crew(id, Aborted)).CrewOfSet(ClientInfo.Device.Screen)
        );

    // A TV page ends at the crew, as the page of a title does.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Posters(string id)
    {
        List<TitlePicture> pictures = await sets.Images(id, InfoPageProvider.PosterType, Aborted);

        return NMCarousel.From(RowKind.Posters, pictures.Select(KitCards.Poster));
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Backdrops(string id)
    {
        List<TitlePicture> pictures = await sets.Images(id, InfoPageProvider.BackdropType, Aborted);

        return NMCarousel.From(RowKind.Backdrops, pictures.Select(KitCards.Backdrop));
    }
}
