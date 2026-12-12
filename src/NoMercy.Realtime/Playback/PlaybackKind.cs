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

namespace NoMercy.Realtime.Playback;

/// <summary>One kind of shared playback: its room, its request events, the old hub method each event stands for, and the methods a party guest may use.</summary>
public sealed record PlaybackKind(
    string RoomKind,
    string EventPrefix,
    IReadOnlyDictionary<string, string> Methods,
    string StateEvent,
    IReadOnlySet<string> GuestMethods
)
{
    public static readonly PlaybackKind Video = new(
        Rooms.RoomNames.VideoSessionKind,
        "video.",
        Named(
            "video.",
            "SetTime",
            "RemoveWatched",
            "StartPlaybackCommand",
            "GetStateCommand",
            "PlaybackCommand",
            "ChangeDeviceCommand"
        ),
        "VideoPlayerState",
        new HashSet<string> { "SetTime", "GetStateCommand", "PlaybackCommand" }
    );

    public static readonly PlaybackKind Music = new(
        Rooms.RoomNames.MusicSessionKind,
        "music.",
        Named(
            "music.",
            "StartPlaybackCommand",
            "GetStateCommand",
            "PlaybackCommand",
            "CurrentTimeCommand",
            "ReportPositionCommand",
            "ReportPositionAtCommand",
            "CurrentTimeForItemCommand",
            "ReportPositionForItemCommand",
            "CrossfadeStartCommand",
            "CrossfadeCompleteCommand",
            "CrossfadeCompleteAtCommand",
            "ChangeDeviceCommand",
            "ChangeVolumeCommand",
            "SetDeviceVolumeCommand"
        ),
        "MusicPlayerState",
        new HashSet<string> { "GetStateCommand", "PlaybackCommand" }
    );

    private static Dictionary<string, string> Named(string prefix, params string[] methods) =>
        methods.ToDictionary(method => prefix + method);
}
