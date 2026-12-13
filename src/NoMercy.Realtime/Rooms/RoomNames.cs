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

using System.Reflection;

namespace NoMercy.Realtime.Rooms;

/// <summary>Every room name, written once: "kind" or "kind:id". The kind decides who may join.</summary>
public static class RoomNames
{
    public const string Server = "server";
    public const string Dashboard = "dashboard";

    /// <summary>The server's load, one message each second while a connection is in the room.</summary>
    public const string DashboardResources = "dashboard:resources";

    /// <summary>The server's log lines, as they are written, while a connection is in the room.</summary>
    public const string DashboardLogs = "dashboard:logs";
    public const string Ripper = "ripper";
    public const string Drives = "drives";

    /// <summary>The owner's live activity log: every row the server records, as it is written.</summary>
    public const string Activity = "activity";

    public const string UserKind = "user";
    public const string DeviceKind = "device";
    public const string PageKind = "page";
    public const string TranscodeKind = "transcode";
    public const string AnalysisKind = "analysis";
    public const string MusicSessionKind = "music-session";
    public const string VideoSessionKind = "video-session";
    public const string PluginKind = "plugin";

    /// <summary>The room every subscriber of a plugin hears; the old plugin hub's group of the plugin.</summary>
    public const string PluginEventsRoom = "events";
    public const string JobKind = "job";

    public static string User(Guid userId) => $"{UserKind}:{userId}";

    public static string Device(string deviceId) => $"{DeviceKind}:{deviceId}";

    public static string Page(string link) => $"{PageKind}:{link}";

    public static string Transcode(string jobId) => $"{TranscodeKind}:{jobId}";

    public static string Analysis(string jobId) => $"{AnalysisKind}:{jobId}";

    public static string MusicSession(string sessionId) => $"{MusicSessionKind}:{sessionId}";

    /// <summary>The playback of one user, or of one watch party for its guests; the id is the user id or the party id.</summary>
    public static string VideoSession(string sessionId) => $"{VideoSessionKind}:{sessionId}";

    public static string PluginEvents(string pluginId) => Plugin(pluginId, PluginEventsRoom);

    /// <summary>The room of one queued job, by its queue id.</summary>
    public static string Job(int jobId) => $"{JobKind}:{jobId}";

    /// <summary>A room a plugin owns: "plugin:watch-party:party:7". The plugin's access hook decides who joins.</summary>
    public static string Plugin(string pluginId, string room) => $"{PluginKind}:{pluginId}:{room}";

    /// <summary>The kind of every room name written above.</summary>
    public static IReadOnlyList<string> Kinds { get; } =
    [
        .. typeof(RoomNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.Name != nameof(PluginEventsRoom))
            .Select(field => KindOf((string)field.GetRawConstantValue()!))
            .Distinct(),
    ];

    public static string KindOf(string room)
    {
        int colon = room.IndexOf(':');
        return colon switch
        {
            < 0 => room,
            _ => room[..colon],
        };
    }

    /// <summary>The part after the kind: the user id of "user:...", the plugin id and room of "plugin:...".</summary>
    public static string IdOf(string room)
    {
        int colon = room.IndexOf(':');
        return colon switch
        {
            < 0 => string.Empty,
            _ => room[(colon + 1)..],
        };
    }
}
