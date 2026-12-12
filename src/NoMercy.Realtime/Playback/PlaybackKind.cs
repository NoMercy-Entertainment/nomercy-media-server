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

using Newtonsoft.Json.Linq;

namespace NoMercy.Realtime.Playback;

/// <summary>One kind of shared playback: its room, its request events, and the old hub method each event stands for.</summary>
public sealed record PlaybackKind(
    string RoomKind,
    string EventPrefix,
    IReadOnlyDictionary<string, string> Methods,
    string StateEvent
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
        "VideoPlayerState"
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
        "MusicPlayerState"
    );

    private static Dictionary<string, string> Named(string prefix, params string[] methods) =>
        methods.ToDictionary(method => prefix + method);
}

/// <summary>One playback request: whose session it acts on and who asked, from which device and connection.</summary>
public sealed record PlaybackCall(
    Guid OwnerId,
    string? DeviceId,
    string ConnectionId,
    string Method,
    JToken? Payload,
    string? AcceptLanguage = null
);

/// <summary>What the shared playback service answers: a status, and the state when the method returns one.</summary>
public sealed record PlaybackResult(int Status, string? Detail = null, object? State = null);

/// <summary>The shared playback service the old video and music hubs call too; /realtime reaches it through here.</summary>
public interface IPlaybackCommands
{
    Task<PlaybackResult> Run(PlaybackKind kind, PlaybackCall call);
}

internal sealed class NoPlaybackCommands : IPlaybackCommands
{
    public const int NotImplemented = 501;

    public Task<PlaybackResult> Run(PlaybackKind kind, PlaybackCall call) =>
        Task.FromResult(new PlaybackResult(NotImplemented, "Playback is not wired on this host"));
}

/// <summary>The host that runs a watch party. A guest's request acts on the host's session.</summary>
public interface IPartyHosts
{
    Guid? HostOf(string partyId);
}

internal sealed class NoPartyHosts : IPartyHosts
{
    public Guid? HostOf(string partyId) => null;
}
