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
using NoMercy.NmSystem.Domain;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>What the owner does with one title of a list.</summary>
public static class ListItemActions
{
    /// <summary>The kind of the action that takes a title off a list, with the time to undo it; its target is the item's route.</summary>
    public const string RemoveKind = "media.list.remove";

    /// <summary>The open triangle today's app has in a list, where the web has the filled one.</summary>
    public const string PlayOutline = "playOutline";

    public const string PlayId = "play";
    public const string UpId = "up";
    public const string DownId = "down";
    public const string RemoveId = "remove";

    public const string PlayTitle = "library.base.play_item";
    public const string NotPlayableTitle = "library.base.not_playable_yet";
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

    /// <summary>Opens the player on the title; a title without a file keeps the button, disabled.</summary>
    public static UiAction Play(ListItemRow item, Screen screen)
    {
        UiAction play = UiActions
            .Navigate(PlayId, new Uri(WatchLinkOf(item), UriKind.Relative))
            .Primary();
        UiAction drawn = screen switch
        {
            Screen.Desktop => play.WithIcon("play"),
            _ => play.WithIcon(PlayOutline),
        };

        return item.Card.HaveItems switch
        {
            > 0 => drawn.WithTitle(PlayTitle, ValuesOf(item)),
            _ => drawn.WithTitle(NotPlayableTitle).Disabled(),
        };
    }

    /// <summary>The page of the title. An episode has none of its own: it opens its show.</summary>
    public static string LinkOf(ListItemRow item) =>
        item.Episode switch
        {
            { } episode => $"/{MediaTypes.TvMediaType}/{episode.TvId}",
            null => $"/{item.Card.Kind}/{item.Card.Id}",
        };

    private static string WatchLinkOf(ListItemRow item) =>
        item.Episode switch
        {
            { } episode => $"{LinkOf(item)}/watch?season={episode.Season}&episode={episode.Number}",
            null => $"{LinkOf(item)}/watch",
        };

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
