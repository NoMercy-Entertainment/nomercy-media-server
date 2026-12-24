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
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>What the owner does with one title of a list.</summary>
public static class ListItemActions
{
    /// <summary>The kind of the action that takes a title off a list, with the time to undo it; its target is the item's route.</summary>
    public const string RemoveKind = "media.list.remove";

    public const string UpId = "up";
    public const string DownId = "down";
    public const string RemoveId = "remove";

    public const string UpTitle = "library.base.move_item_up";
    public const string DownTitle = "library.base.move_item_down";
    public const string RemoveTitle = "library.base.remove_from_list";

    /// <summary>Move up, move down and remove; a title at an end keeps the button there, disabled.</summary>
    public static UiAction[] Of(Guid listId, ListPlace place) =>
        [
            Swap(UpId, listId, place.Item, place.Above)
                .WithTitle(UpTitle, ValuesOf(place.Item))
                .WithIcon("chevronUp"),
            Swap(DownId, listId, place.Item, place.Below)
                .WithTitle(DownTitle, ValuesOf(place.Item))
                .WithIcon("chevronDown"),
            Remove(listId, place.Item),
        ];

    private static UiAction Swap(string id, Guid listId, ListItemRow item, ListItemRow? other)
    {
        UiAction swap = UiActions.Request<ListPageController>(
            id,
            nameof(ListPageController.Swap),
            new ListSwap { Item = item.Id, With = other?.Id ?? item.Id },
            listId
        );

        return other switch
        {
            null => swap.Disabled(),
            _ => swap,
        };
    }

    private static UiAction Remove(Guid listId, ListItemRow item) =>
        new UiAction
        {
            Id = RemoveId,
            Action = new() { Kind = RemoveKind, Target = $"/playlists/{listId}/items/{item.Id}" },
        }
            .WithTitle(RemoveTitle, ValuesOf(item))
            .WithIcon("trash")
            .Destructive();

    private static object ValuesOf(ListItemRow item) => new { title = item.Card.Title };
}
