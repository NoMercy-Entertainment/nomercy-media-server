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

namespace NoMercy.Authorization;

/// <summary>The one list of named rights. Role bundles and the policy provider read it, so they cannot drift.</summary>
public static class MediaPermissionCatalog
{
    public static readonly IReadOnlyList<MediaPermissionDefinition> All =
    [
        Viewer(MediaPermissionKeys.PlaybackRead, MediaPermissionCategory.Playback),
        Viewer(MediaPermissionKeys.PlaybackControl, MediaPermissionCategory.Playback),
        Viewer(MediaPermissionKeys.PlaybackStart, MediaPermissionCategory.Playback),
        Viewer(MediaPermissionKeys.HistoryWrite, MediaPermissionCategory.Playback),
        Viewer(MediaPermissionKeys.PlaybackLive, MediaPermissionCategory.Playback),
        Viewer(MediaPermissionKeys.LibraryRead, MediaPermissionCategory.Library),
        Viewer(MediaPermissionKeys.MediaRead, MediaPermissionCategory.Library),
        Viewer(MediaPermissionKeys.MusicRead, MediaPermissionCategory.Library),
        Viewer(MediaPermissionKeys.PlaylistsManage, MediaPermissionCategory.Library),
        Viewer(MediaPermissionKeys.ServerInfo, MediaPermissionCategory.Server),
        Viewer(MediaPermissionKeys.ActivityReport, MediaPermissionCategory.Server),
        Optical(MediaPermissionKeys.OpticalUse, MediaPermissionCategory.Optical),
        Manager(MediaPermissionKeys.LibraryManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.MediaManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.MusicManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.VisualizersManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.OpticalManage, MediaPermissionCategory.Optical),
        Manager(MediaPermissionKeys.EncoderManage, MediaPermissionCategory.Encoding),
        Manager(MediaPermissionKeys.StorageBrowse, MediaPermissionCategory.Server, sensitive: true),
        Manager(MediaPermissionKeys.DevicesManage, MediaPermissionCategory.Server, sensitive: true),
        Manager(
            MediaPermissionKeys.SecurityManage,
            MediaPermissionCategory.Server,
            sensitive: true
        ),
        Manager(MediaPermissionKeys.LogsRead, MediaPermissionCategory.Server, sensitive: true),
        Manager(MediaPermissionKeys.ActivityRead, MediaPermissionCategory.Server),
        Manager(MediaPermissionKeys.ActivityManage, MediaPermissionCategory.Server),
        Manager(
            MediaPermissionKeys.ServerConfigure,
            MediaPermissionCategory.Server,
            sensitive: true
        ),
        Manager(MediaPermissionKeys.DriversRead, MediaPermissionCategory.Server, sensitive: true),
        Manager(
            MediaPermissionKeys.UsersPermissions,
            MediaPermissionCategory.Users,
            sensitive: true
        ),
        Owner(MediaPermissionKeys.UsersManage, MediaPermissionCategory.Users),
        Owner(MediaPermissionKeys.DriversManage, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.ServerAdmin, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.EncoderAdmin, MediaPermissionCategory.Encoding),
        Owner(MediaPermissionKeys.StorageManage, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.BackupsManage, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.PluginsManage, MediaPermissionCategory.Plugins),
    ];

    public static readonly IReadOnlySet<string> Keys = All.Select(definition => definition.Key)
        .ToHashSet(StringComparer.Ordinal);

    public static bool Contains(string key) => Keys.Contains(key);

    public static IReadOnlySet<string> KeysAt(MediaPermissionLevel level) =>
        All.Where(definition => definition.Level == level)
            .Select(definition => definition.Key)
            .ToHashSet(StringComparer.Ordinal);

    private static MediaPermissionDefinition Viewer(string key, string category) =>
        new(key, category, MediaPermissionLevel.Viewer, false);

    private static MediaPermissionDefinition Optical(string key, string category) =>
        new(key, category, MediaPermissionLevel.Optical, false);

    private static MediaPermissionDefinition Manager(
        string key,
        string category,
        bool sensitive = false
    ) => new(key, category, MediaPermissionLevel.Manager, sensitive);

    private static MediaPermissionDefinition Owner(string key, string category) =>
        new(key, category, MediaPermissionLevel.Owner, true);
}
