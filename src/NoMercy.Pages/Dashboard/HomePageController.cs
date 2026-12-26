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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Activity;
using NoMercy.Problems;
using NoMercy.Rune;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Pages.Dashboard;

/// <summary>One place the dashboard home sends a user to, and the right that place needs (none: every dashboard user).</summary>
public sealed record Shortcut(
    string Key,
    Text Label,
    string Route,
    string? Right = null,
    bool NeedsDiscDrive = false
);

/// <summary>The landing page of the dashboard: the server, how much it holds, recent activity and a way into every dashboard page.</summary>
[Authorize(Policy = MediaPermissionKeys.ServerStatus)]
[Tags("Dashboard Home")]
[Page("pages/dashboard", Title = "dashboard.home.title")]
public class HomePageController(
    IServerStatus status,
    AdminQueries queries,
    ActivityFeedReader feed,
    IDriveMonitor drives
) : StatusPage
{
    public const string ShutdownId = "shutdown";
    public const string RestartId = "restart";
    private const int InboxLimit = 500;

    public static readonly IReadOnlyList<Shortcut> Shortcuts =
    [
        new("system", "nav.system", "/dashboard/system", MediaPermissionKeys.ServerStatus),
        new("encoding", "dashboard.encoder.encoding", "/dashboard/encoding"),
        new("activity", "nav.activity", "/dashboard/activity", MediaPermissionKeys.ActivityRead),
        new("libraries", "nav.libraries", "/dashboard/libraries"),
        new("users", "nav.users", "/dashboard/users", MediaPermissionKeys.UsersManage),
        new("devices", "nav.devices", "/dashboard/devices", MediaPermissionKeys.DevicesManage),
        new(
            "configuration",
            "nav.configuration",
            "/dashboard/configuration",
            MediaPermissionKeys.ServerConfigure
        ),
        new("logs", "nav.logs", "/dashboard/logs"),
        new("specials", "library.base.specials", "/dashboard/specials"),
        new("recommendations", "nav.recommendations", "/dashboard/recommendations/movies"),
        new("ripper", "nav.ripper", "/dashboard/ripper", NeedsDiscDrive: true),
        new("incomplete-encodes", "nav.incomplete_encodes", "/dashboard/incomplete-encodes"),
        new("live-sessions", "nav.live_sessions", "/dashboard/live-sessions"),
        new(
            "notifications",
            "nav.notifications",
            "/dashboard/notifications",
            MediaPermissionKeys.NotificationsSend
        ),
        new("inbox", "nav.inbox", "/dashboard/inbox"),
        new("storage", "nav.storage", "/dashboard/storage", MediaPermissionKeys.DriversRead),
        new(
            "storage-usage",
            "dashboard.storage_usage.title",
            "/dashboard/storage/usage",
            MediaPermissionKeys.StorageManage
        ),
        new("backups", "dashboard.backups.title", "/dashboard/backups"),
        new("intake", "nav.intake", "/dashboard/intake"),
        new("encoding-history", "nav.encoding_history", "/dashboard/encoding-history"),
        new("encoder-profiles", "nav.encoder_profiles", "/dashboard/encoderprofiles"),
        new("plugins", "nav.plugins", "/dashboard/plugins"),
        new("content-analysis", "nav.content_analysis", "/dashboard/content-analysis"),
        new("distribution", "dashboard.distribution.distribution", "/dashboard/distribution"),
        new("reclaim", "dashboard.reclaim.title", "/dashboard/reclaim"),
        new("hardware", "nav.hardware", "/dashboard/hardware"),
        new("jobs", "dashboard.jobs.server_tasks", "/dashboard/jobs"),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMDataTable?> Server()
    {
        ServerFacts facts = await status.Info(Aborted);

        return Facts(MediaPermissionKeys.ServerInfo, ColumnKind.Text, () =>
            [
                new("server", "common.server", facts.Name),
                new("version", "common.version", facts.Version ?? string.Empty),
                new("os", "nav.system", facts.Os),
                new("arch", "common.architecture", facts.Arch),
            ]
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [
        UpdateOn(When.PageLoad),
        UpdateOn<Library>,
        UpdateOn<User>,
        UpdateOn<DeviceData>,
        UpdateOn<InboxItem>
    ]
    public async Task<NMDataTable?> Counts()
    {
        IEnumerable<StatusRow> rows = await CountRows();
        return Facts(MediaPermissionKeys.ServerInfo, ColumnKind.Number, () => rows);
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMDataTable? Links() =>
        Facts(MediaPermissionKeys.ServerInfo, ColumnKind.Link, () =>
            VisibleShortcuts(Shortcuts, drives.GetDrives().Count > 0, right =>
                    ClientInfo.Account.Can(right)
                )
                .Select(shortcut => new StatusRow(
                    shortcut.Key,
                    shortcut.Label,
                    shortcut.Route,
                    shortcut.Route
                ))
        );

    /// <summary>The shortcuts this viewer may use; the disc ones need a disc drive the server can reach.</summary>
    public static IEnumerable<Shortcut> VisibleShortcuts(
        IEnumerable<Shortcut> all,
        bool hasDiscDrive,
        Func<string, bool> can
    ) =>
        all.Where(shortcut =>
            (shortcut.Right is null || can(shortcut.Right))
            && (!shortcut.NeedsDiscDrive || hasDiscDrive)
        );

    [Slot]
    [UpdateOn<ActivityLog>]
    [UpdateOn(When.PageLoad)]
    [ShowFor(Screen.Desktop, Screen.Phone, Screen.Tv)]
    public Task<IEnumerable<NMActivityItem>> Recent() => RecentActivity(feed);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMButton? Power() =>
        Button(
            MediaPermissionKeys.ServerPower,
            "dashboard.server.shut_down",
            UiActions.Request<HomePageController>(ShutdownId, nameof(Shutdown))
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMButton? Restart() =>
        Button(
            MediaPermissionKeys.ServerPower,
            "dashboard.server.restart",
            UiActions.Request<HomePageController>(RestartId, nameof(RestartServer))
        );

    // The stop runs after the answer is sent, so the caller still gets it.
    [HttpPost("restart")]
    public WriteAnswer RestartServer()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.ServerPower))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        WriteResult<Action> result = status.BeginRestart();
        Action complete = result.OrThrow();
        HttpContext.Response.OnCompleted(() =>
        {
            complete();
            return Task.CompletedTask;
        });
        return new() { Message = Words.Verbatim(result.Message) };
    }

    [HttpPost("shutdown")]
    public WriteAnswer Shutdown()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.ServerPower))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        WriteResult<bool> result = status.Shutdown();
        result.OrThrow();
        return new() { Message = Words.Verbatim(result.Message) };
    }

    private async Task<IEnumerable<StatusRow>> CountRows() =>
        [
            new(
                "libraries",
                "nav.libraries",
                Raw.Number((await queries.Libraries(ClientInfo.Account.UserId(), Aborted)).Count)
            ),
            .. await ManagedCounts(),
            new(
                "inbox",
                "dashboard.home.inbox_items",
                Raw.Number((await queries.Inbox(null, InboxLimit, Aborted)).Count)
            ),
        ];

    private async Task<IEnumerable<StatusRow>> ManagedCounts()
    {
        List<StatusRow> rows = [];

        if (ClientInfo.Account.Can(MediaPermissionKeys.UsersManage))
            rows.Add(new("users", "nav.users", Raw.Number((await queries.Users(Aborted)).Count)));

        if (ClientInfo.Account.Can(MediaPermissionKeys.DevicesManage))
            rows.Add(
                new("devices", "nav.devices", Raw.Number((await queries.AllDevices(Aborted)).Count))
            );

        return rows;
    }
}
