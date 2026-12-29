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

using NoMercy.Database.Queries.Playlists;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The lists of the user as a TV draws them: a tile that makes one, and a list under its big picture.</summary>
public static class ListTvView
{
    public const string FirstListMessage = "library.base.create_first_list_message";

    /// <summary>The tile stands before the first list; with no list yet the words stand beside it.</summary>
    public static NMGrid Started(NMGrid grid, IEnumerable<IComponent?> shown) =>
        grid.WithItems([CreateTile(), .. shown]).WithProperties(RoomUnder(TitleGap));

    /// <summary>The titles of one list, under its big picture.</summary>
    public static NMGrid? Titles(NMGrid? titles) => titles?.WithProperties(RoomUnder(PictureGap));

    // Seven across, as the rows of the home page have on a TV; the gaps are today's own.
    private const int Columns = 7;
    private const int CardGap = 8;
    private const int SideRoom = 40;
    private const int FootRoom = 36;
    private const int TitleGap = 8;
    private const int PictureGap = 28;

    private static GridProperties RoomUnder(int top) =>
        new()
        {
            Columns = Columns,
            Spacing = CardGap,
            PaddingTop = top,
            PaddingStart = SideRoom,
            PaddingEnd = SideRoom,
            PaddingBottom = FootRoom,
        };

    private static NMActionTile CreateTile() =>
        new NMActionTile().WithId(ListActions.CreateId).WithActions(ListActions.Create());

    /// <summary>The name and the description over the picture of the first title; it does not follow the title in focus.</summary>
    public static NMHero BigPicture(UserPlaylistDetail list, ListPlace? first)
    {
        PageCard? card = first switch
        {
            null => null,
            _ => PageCard.From(first.Item.Card),
        };

        return new NMHero()
            .WithTitle(list.Name)
            .WithOverview(list.Description ?? string.Empty)
            .WithBackdrop(card?.Backdrop ?? card?.Poster ?? string.Empty)
            .WithIsFixed();
    }

    public static NMInfoHero Buttons(UserPlaylistDetail list) =>
        new NMInfoHero().WithControls(ListActions.Edit(list), ListActions.Delete(list.Id));
}
