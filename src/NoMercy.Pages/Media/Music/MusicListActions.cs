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

using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>What a user does with a track list; the client's music player runs play and queue.</summary>
public static class MusicListActions
{
    /// <summary>The kind of the action that starts the player on a track of a list.</summary>
    public const string PlayTrack = "music.track.play";
    public const string PlayTitle = "common.play";

    private const string TypeField = "type";
    private const string ListIdField = "listId";
    private const string TrackIdField = "trackId";
    private const string PlayIcon = "play";

    public const string FavoriteTitle = "components.buttons.favorite";
    public const string UnfavoriteTitle = "components.buttons.unfavorite";

    /// <summary>The kind of the action that opens the client's own window for the name, text and cover.</summary>
    public const string OpenEdit = "music.record.edit";
    public const string EditId = "edit-cover";
    public const string EditTitle = "music.change_cover";

    /// <summary>A press on the cover of the head; the window starts with what the album or playlist has now.</summary>
    [Words(EditTitle)]
    public static UiAction Edit(MusicHeadRow row, MusicTrackList list) =>
        new UiAction
        {
            Id = EditId,
            Action = new()
            {
                Kind = OpenEdit,
                Target = list.Link.OriginalString,
                Body = new Dictionary<string, string>
                {
                    [TypeField] = list.Type,
                    [ListIdField] = list.Id.ToString(),
                    ["name"] = row.Name,
                    ["description"] = row.Description ?? string.Empty,
                    ["cover"] = MusicStartPageController.Served(row.Cover) ?? string.Empty,
                },
            },
        }.WithTitle(EditTitle);

    /// <summary>The buttons of the list: play from the first track, share, and like where a list has it.</summary>
    /// <remarks>As today's app: a phone and a tablet have no share, and a TV has a way back in its place.</remarks>
    public static UiAction?[] Of(
        MusicTrackList list,
        Guid firstTrack,
        bool isLiked,
        Screen screen = Screen.Desktop
    ) =>
        [
            Play(NMTrackList.ActionIds.MusicListPlay, firstTrack, list)
                .WithTitle(PlayTitle)
                .WithIcon(PlayIcon),
            screen switch
            {
                Screen.Phone or Screen.Tablet => null,
                Screen.Tv => Back(),
                _ => TitleActions.Share(list.Link),
            },
            list.IsRecord switch
            {
                true => Like(list.Link, isLiked, screen),
                false => null,
            },
        ];

    /// <summary>The kind of the action that closes the page; a client that does not know it hides the button.</summary>
    public const string LeaveKind = "page.leave";
    public const string BackTitle = "common.back";

    [Words(BackTitle)]
    private static UiAction Back() =>
        new UiAction
        {
            Id = "back",
            Action = new() { Kind = LeaveKind, Target = string.Empty },
        }
            .WithTitle(BackTitle)
            .WithIcon("chevronLeft");

    /// <summary>The heart of a list or a track; in the app a filled one is named after what a press does.</summary>
    [Words(FavoriteTitle, UnfavoriteTitle)]
    public static UiAction Like(Uri link, bool isLiked, Screen screen)
    {
        UiAction like = TitleActions.Like(link, isLiked);

        return (isLiked, screen) switch
        {
            (true, Screen.Phone or Screen.Tablet or Screen.Tv) => like.WithTitle(UnfavoriteTitle),
            _ => like.WithTitle(FavoriteTitle),
        };
    }

    // The client starts its music player on the track: StartPlaybackCommand(type, listId, trackId).
    public static UiAction Play(string id, Guid trackId, MusicTrackList list) =>
        new()
        {
            Id = id,
            Action = new()
            {
                Kind = PlayTrack,
                Target = trackId.ToString(),
                Body = new Dictionary<string, string>
                {
                    [TypeField] = list.Type,
                    [ListIdField] = list.Id.ToString(),
                },
            },
        };

    /// <summary>Puts one track behind the queue; with nothing playing the client starts the list on it.</summary>
    public static UiAction QueueTrack(MusicTrackList list, Guid trackId) =>
        new()
        {
            Id = NMTrackList.ActionIds.MusicListQueue,
            Action = new()
            {
                Kind = NMTrackList.ActionIds.MusicListQueue,
                Target = list.Link.OriginalString,
                Body = PlaceIn(list, trackId),
            },
        };

    /// <summary>Where a track sits: the kind and the id of its list, and the track.</summary>
    public static Dictionary<string, string> PlaceIn(MusicTrackList list, Guid trackId) =>
        new()
        {
            [TypeField] = list.Type,
            [ListIdField] = list.Id.ToString(),
            [TrackIdField] = trackId.ToString(),
        };
}
