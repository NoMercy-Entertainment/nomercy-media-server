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
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The titles of one list as rows, in the order its owner keeps them.</summary>
public static class ListRows
{
    private const string RowsId = "list-rows";

    /// <summary>One row for each title; null for a list without one.</summary>
    public static NMContainer? Of(Guid listId, IReadOnlyList<ListPlace> places, Screen screen) =>
        places.Count switch
        {
            0 => null,
            _ => new NMContainer()
                .WithId(RowsId)
                .WithLayout(ContainerLayout.Column)
                .WithProperties(RoomOn(screen))
                .WithItems(places.Select(place => Row(listId, place, screen))),
        };

    // Today's web list, and the column of today's app list (MyListItemRow.kt).
    private static ContainerProperties RoomOn(Screen screen) =>
        screen switch
        {
            Screen.Desktop => new()
            {
                HorizontalPadding = 20,
                VerticalPadding = 16,
                Spacing = 4,
            },
            _ => new()
            {
                HorizontalPadding = 16,
                VerticalPadding = 8,
                Spacing = 6,
            },
        };

    private static NMTitleRow Row(Guid listId, ListPlace place, Screen screen)
    {
        ListItemRow item = place.Item;
        NMTitleRow row = new NMTitleRow()
            .WithId(item.Id.ToString())
            .WithShows(Shown.As(item.Card.Kind, item.Card.Id))
            .WithTitle(item.Card.Title)
            .WithIcon(
                screen switch
                {
                    Screen.Desktop => IconOf(item.Card.Kind),
                    _ => AppIconOf(item.Card.Kind),
                }
            )
            .WithLink(ListItemActions.LinkOf(item))
            .WithActions([
                ListItemActions.Play(item, screen),
                .. ListItemActions.Of(listId, place),
            ]);

        if ((item.Card.Poster ?? item.Card.Backdrop) is { } picture)
            row = row.WithPicture(picture);
        if (item.Released is { } released)
            row = row.WithYear(released.Year);
        if (item.DurationSeconds > 0)
            row = row.WithDuration(item.DurationSeconds);

        return row;
    }

    private static string IconOf(string kind) =>
        kind switch
        {
            MediaTypes.MovieMediaType => "movieClap",
            MediaTypes.TvMediaType => "monitor",
            MediaTypes.EpisodeMediaType => "playCircle",
            _ => "sparkles",
        };

    // Today's app marks a kind with another icon than the web (ListsSupport.kt).
    private static string AppIconOf(string kind) =>
        kind switch
        {
            MediaTypes.MovieMediaType => "playCircle",
            MediaTypes.TvMediaType => "mediaPlayer",
            MediaTypes.EpisodeMediaType => ListItemActions.PlayOutline,
            _ => "check",
        };
}
