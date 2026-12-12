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

using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Authorization;

/// <summary>The closed set of named rights. A policy name equal to one of these is a right check.</summary>
public static class MediaPermissionKeys
{
    public const string PlaybackRead = GuestPermission.PlaybackRead;
    public const string PlaybackControl = GuestPermission.PlaybackControl;
    public const string PlaybackStart = GuestPermission.PlaybackStart;
    public const string HistoryWrite = GuestPermission.HistoryWrite;
    public const string PlaybackLive = "playback.live";
    public const string LibraryRead = "library.read";
    public const string MediaRead = "media.read";
    public const string MusicRead = "music.read";
    public const string PlaylistsManage = "playlists.manage";
    public const string ServerInfo = "server.info";
    public const string ActivityReport = "activity.report";
    public const string ReferenceRead = "reference.read";
    public const string TrailersManage = "trailers.manage";

    public const string OpticalUse = "optical.use";

    public const string LibraryManage = "library.manage";
    public const string MoviesManage = "movies.manage";
    public const string TvManage = "tv.manage";
    public const string CollectionsManage = "collections.manage";
    public const string SpecialsManage = "specials.manage";
    public const string SegmentsManage = "segments.manage";
    public const string FilesSearch = "files.search";
    public const string IntakeManage = "intake.manage";
    public const string ServerStatus = "server.status";
    public const string NotificationsSend = "notifications.send";
    public const string TasksManage = "tasks.manage";
    public const string ReclaimManage = "reclaim.manage";
    public const string MusicManage = "music.manage";
    public const string VisualizersManage = "visualizers.manage";
    public const string OpticalManage = "optical.manage";
    public const string EncoderManage = "encoder.manage";
    public const string StorageBrowse = "storage.browse";
    public const string DevicesManage = "devices.manage";
    public const string SecurityManage = "security.manage";
    public const string LogsRead = "logs.read";
    public const string ActivityRead = "activity.read";
    public const string ActivityManage = "activity.manage";
    public const string ServerConfigure = "server.configure";
    public const string DriversRead = "drivers.read";
    public const string UsersPermissions = "users.permissions";

    public const string UsersManage = "users.manage";
    public const string DriversManage = "drivers.manage";
    public const string ServerPower = "server.power";
    public const string ServerWorkload = "server.workload";
    public const string ServerWallpaper = "server.wallpaper";
    public const string PublishersManage = "publishers.manage";
    public const string AnalysisRun = "analysis.run";
    public const string EncoderAdmin = "encoder.admin";
    public const string StorageManage = "storage.manage";
    public const string BackupsManage = "backups.manage";
    public const string PluginsManage = "plugins.manage";
}
