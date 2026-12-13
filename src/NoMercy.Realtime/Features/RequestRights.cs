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

using Microsoft.Extensions.Logging;
using NoMercy.Authorization;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Dashboard;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Realtime.Users;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Features;

/// <summary>The one named right each request the hub routes needs, by room kind and event. Any other request is unknown.</summary>
public static class RequestRights
{
    public const string NotHeld = "This request needs a right the caller does not hold";

    private static readonly IReadOnlyDictionary<(string Kind, string Event), string?> Keys =
        KeysOfRequests();

    /// <summary>The key of a request; null for a plugin message, which its plugin room's own access decides.</summary>
    public static string? KeyOf(string kind, string eventName) =>
        Keys.GetValueOrDefault((kind, eventName));

    public static bool Knows(string kind, string eventName) => Keys.ContainsKey((kind, eventName));

    /// <summary>Every request the hub routes, by room kind and event.</summary>
    public static IReadOnlyCollection<(string Kind, string Event)> Known => [.. Keys.Keys];

    /// <summary>The refusal of a request the caller may not make, or null when it may.</summary>
    public static RealtimeReply? RefusalFor(
        RealtimeCaller caller,
        Envelope envelope,
        ILogger? logger = null
    )
    {
        string kind = RoomNames.KindOf(envelope.Topic);

        if (!Knows(kind, envelope.Event))
            return Refusal.Of(404, "Unknown request", envelope.Event);

        if (KeyOf(kind, envelope.Event) is not { } key)
            return null;

        if (RightsLog.Write(logger, caller.Holds(key), key, caller.UserId))
            return null;

        return Refusal.Of(403, NotHeld, envelope.Event);
    }

    private static Dictionary<(string Kind, string Event), string?> KeysOfRequests()
    {
        Dictionary<(string Kind, string Event), string?> keys = new()
        {
            [(RoomNames.DeviceKind, DeviceEvents.Hello)] = MediaPermissionKeys.PlaybackRead,
            [(RoomNames.DeviceKind, DeviceEvents.State)] = MediaPermissionKeys.PlaybackRead,
            [(RoomNames.DeviceKind, TransferEvents.Request)] = MediaPermissionKeys.PlaybackStart,
            [(RoomNames.DeviceKind, TransferEvents.Ack)] = MediaPermissionKeys.PlaybackStart,
            [(RoomNames.DeviceKind, TransferEvents.Fail)] = MediaPermissionKeys.PlaybackStart,
            [(RoomNames.DeviceKind, TransferEvents.Stopped)] = MediaPermissionKeys.PlaybackStart,
            [(RoomNames.UserKind, UserEvents.SettingChanged)] = MediaPermissionKeys.PlaybackControl,
            [(RoomNames.PluginKind, PluginEvents.Send)] = null,
            [(RoomNames.Dashboard, DashboardEvents.ResourcesStart)] =
                MediaPermissionKeys.ServerStatus,
            [(RoomNames.Dashboard, DashboardEvents.ResourcesStop)] =
                MediaPermissionKeys.ServerStatus,
        };

        AddPlayback(keys, PlaybackKind.Video);
        AddPlayback(keys, PlaybackKind.Music);

        return keys;
    }

    private static void AddPlayback(
        Dictionary<(string Kind, string Event), string?> keys,
        PlaybackKind playback
    )
    {
        foreach ((string eventName, PlaybackMethod method) in playback.Methods)
            keys[(playback.RoomKind, eventName)] = method.Permission;
    }
}
