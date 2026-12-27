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
    public const string QueueTitle = "common.add";

    private const string TypeField = "type";
    private const string ListIdField = "listId";
    private const string TrackIdField = "trackId";
    private const string PlayIcon = "play";
    private const string QueueIcon = "add";

    public const string UnfavoriteTitle = "components.buttons.unfavorite";

    /// <summary>The buttons of the list: play from the first track, share, and like and add where a list has them.</summary>
    /// <remarks>A phone and a tablet have no share and no add, as today's app.</remarks>
    public static UiAction?[] Of(
        MusicTrackList list,
        Guid firstTrack,
        bool isLiked,
        bool isHandheld = false
    ) =>
        [
            Play(NMTrackList.ActionIds.MusicListPlay, firstTrack, list)
                .WithTitle(PlayTitle)
                .WithIcon(PlayIcon),
            isHandheld switch
            {
                true => null,
                false => TitleActions.Share(list.Link),
            },
            list.IsRecord switch
            {
                true => Like(list.Link, isLiked, isHandheld),
                false => null,
            },
            (list.IsRecord, isHandheld) switch
            {
                (true, false) => Queue(list),
                _ => null,
            },
        ];

    /// <summary>The heart of a list or a track; on a phone a filled one is named after what a press does.</summary>
    [Words(UnfavoriteTitle)]
    public static UiAction Like(Uri link, bool isLiked, bool isHandheld)
    {
        UiAction like = TitleActions.Like(link, isLiked);

        return (isLiked, isHandheld) switch
        {
            (true, true) => like.WithTitle(UnfavoriteTitle),
            _ => like,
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

    // The client reads the tracks from the address of the list and puts them behind its queue.
    private static UiAction Queue(MusicTrackList list) =>
        new UiAction
        {
            Id = NMTrackList.ActionIds.MusicListQueue,
            Action = new()
            {
                Kind = NMTrackList.ActionIds.MusicListQueue,
                Target = list.Link.OriginalString,
            },
        }
            .WithTitle(QueueTitle)
            .WithIcon(QueueIcon);

    /// <summary>The same for one track; with nothing playing the client starts the list on it.</summary>
    public static UiAction QueueTrack(MusicTrackList list, Guid trackId)
    {
        UiAction queue = Queue(list);

        return queue with
        {
            Action = queue.Action with { Body = PlaceIn(list, trackId) },
        };
    }

    /// <summary>Where a track sits: the kind and the id of its list, and the track.</summary>
    public static Dictionary<string, string> PlaceIn(MusicTrackList list, Guid trackId) =>
        new()
        {
            [TypeField] = list.Type,
            [ListIdField] = list.Id.ToString(),
            [TrackIdField] = trackId.ToString(),
        };
}
