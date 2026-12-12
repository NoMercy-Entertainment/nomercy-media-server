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

using System.Collections.Frozen;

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
        Viewer(MediaPermissionKeys.ReferenceRead, MediaPermissionCategory.Server),
        Viewer(MediaPermissionKeys.TrailersManage, MediaPermissionCategory.Library),
        AddOn(MediaPermissionKeys.OpticalUse, MediaPermissionCategory.Optical),
        Manager(MediaPermissionKeys.LibraryManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.MoviesManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.TvManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.CollectionsManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.SpecialsManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.SegmentsManage, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.FilesSearch, MediaPermissionCategory.Library),
        Manager(MediaPermissionKeys.IntakeManage, MediaPermissionCategory.Library, sensitive: true),
        Manager(MediaPermissionKeys.ServerStatus, MediaPermissionCategory.Server, sensitive: true),
        Manager(MediaPermissionKeys.NotificationsSend, MediaPermissionCategory.Server),
        Manager(MediaPermissionKeys.TasksManage, MediaPermissionCategory.Server),
        Manager(MediaPermissionKeys.ReclaimManage, MediaPermissionCategory.Server, sensitive: true),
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
        Manager(MediaPermissionKeys.ActivityRead, MediaPermissionCategory.Server, sensitive: true),
        Manager(
            MediaPermissionKeys.ActivityManage,
            MediaPermissionCategory.Server,
            sensitive: true
        ),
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
        Owner(MediaPermissionKeys.ServerPower, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.ServerWorkload, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.ServerWallpaper, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.EncoderAdmin, MediaPermissionCategory.Encoding),
        Owner(MediaPermissionKeys.AnalysisRun, MediaPermissionCategory.Encoding),
        Owner(MediaPermissionKeys.PublishersManage, MediaPermissionCategory.Encoding),
        Owner(MediaPermissionKeys.StorageManage, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.BackupsManage, MediaPermissionCategory.Server),
        Owner(MediaPermissionKeys.PluginsManage, MediaPermissionCategory.Plugins),
    ];

    public static readonly FrozenSet<string> Keys = KeysWhere(_ => true);

    public static bool Contains(string key) => Keys.Contains(key);

    public static FrozenSet<string> KeysAt(MediaPermissionLevel level) =>
        KeysWhere(definition => definition.Level == level);

    public static FrozenSet<string> AddOnKeys() => KeysWhere(definition => definition.IsAddOn);

    private static FrozenSet<string> KeysWhere(Func<MediaPermissionDefinition, bool> match) =>
        All.Where(match).Select(definition => definition.Key).ToFrozenSet(StringComparer.Ordinal);

    private static MediaPermissionDefinition Viewer(string key, string category) =>
        new(key, category, MediaPermissionLevel.Viewer, IsSensitive: false, IsAddOn: false);

    private static MediaPermissionDefinition AddOn(string key, string category) =>
        new(key, category, MediaPermissionLevel.Manager, IsSensitive: false, IsAddOn: true);

    private static MediaPermissionDefinition Manager(
        string key,
        string category,
        bool sensitive = false
    ) => new(key, category, MediaPermissionLevel.Manager, sensitive, IsAddOn: false);

    private static MediaPermissionDefinition Owner(string key, string category) =>
        new(key, category, MediaPermissionLevel.Owner, IsSensitive: true, IsAddOn: false);
}
