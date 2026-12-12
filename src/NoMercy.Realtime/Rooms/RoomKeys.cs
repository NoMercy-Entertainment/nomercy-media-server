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

using NoMercy.Authorization;

namespace NoMercy.Realtime.Rooms;

/// <summary>The one named right each member room kind needs, at the level the old rule had.</summary>
public static class RoomKeys
{
    private static readonly IReadOnlyDictionary<string, string> ByKind = new Dictionary<
        string,
        string
    >
    {
        [RoomNames.Server] = MediaPermissionKeys.ServerInfo,
        [RoomNames.PageKind] = MediaPermissionKeys.LibraryRead,
        [RoomNames.AnalysisKind] = MediaPermissionKeys.MediaRead,
        [RoomNames.Dashboard] = MediaPermissionKeys.LogsRead,
        [RoomNames.Ripper] = MediaPermissionKeys.ServerWorkload,
        [RoomNames.Drives] = MediaPermissionKeys.ServerWorkload,
        [RoomNames.Activity] = MediaPermissionKeys.ServerWorkload,
        [RoomNames.JobKind] = MediaPermissionKeys.ServerWorkload,
    };

    /// <summary>The closed list of kinds with no key: identity or the kind's own access rule decides them.</summary>
    public static readonly IReadOnlySet<string> DecidedByIdentityOrOwnRule = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        RoomNames.UserKind,
        RoomNames.DeviceKind,
        RoomNames.TranscodeKind,
        RoomNames.MusicSessionKind,
        RoomNames.VideoSessionKind,
        RoomNames.PluginKind,
    };

    /// <summary>The key of a kind decided by a right; null for a kind in <see cref="DecidedByIdentityOrOwnRule"/>.</summary>
    public static string? Of(string kind) => ByKind.GetValueOrDefault(kind);
}
